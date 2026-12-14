// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the PostScript operators and loss counters produced by individual drawing operations.</summary>
public sealed class PostScriptContentDeviceFuzzTests
{
    /// <summary>The two low bits select fill, stroke, both, or neither.</summary>
    private const int PaintMask = 3;

    /// <summary>The high bit requests a glyph clip.</summary>
    private const int ClipBit = 4;

    /// <summary>The fill and clipping rules survive independently of whether the stroke or fill paints anything.</summary>
    [Test]
    public void PathsUseTheirOwnRuleAndPaint() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (width, empty, evenOdd, noFill, noStroke) =>
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var device = new PostScriptContentDevice(new(output));
            var state = new GraphicsState { LineWidth = width, Dash = new float[] { width, 1 }, Ctm = Matrix3x2.CreateTranslation(width, 1) };
            state.Fill = state.Fill with { PaintsNothing = noFill };
            state.Stroke = state.Stroke with { PaintsNothing = noStroke };
            var path = Path(width, empty);
            device.Save();
            device.BeginMarkedContent("P"u8, null);
            device.Clip(path, evenOdd, state.Ctm);
            device.Fill(path, evenOdd, ref state);
            device.Stroke(path, ref state);
            device.EndMarkedContent();
            device.Restore();
            var text = output.ToString();
            return !device.RetainsPaths && text.StartsWith("gsave\n", StringComparison.Ordinal) && text.EndsWith("grestore\n", StringComparison.Ordinal)
                && text.Contains(evenOdd ? "eoclip newpath setmatrix" : "clip newpath setmatrix", StringComparison.Ordinal)
                && text.Contains(evenOdd ? "eofill grestore" : "fill grestore", StringComparison.Ordinal) == (!noFill && !empty)
                && text.Contains($"{width} setlinewidth", StringComparison.Ordinal) == (!noStroke && !empty)
                && device.Skipped == 0 && device.Approximated == 0;
        });

    /// <summary>Group and paint transparency are counted separately, with one approximation per operation.</summary>
    [Test]
    public void CountsTransparencyOnceForEachOperation() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (translucent, blend, masked) =>
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var device = new PostScriptContentDevice(new(output));
            using var recording = device.CreatePictureDevice(default);
            using var picture = recording.Finish();
            var alpha = translucent ? 0 : 1;
            var group = new GroupInfo(true, false, alpha, blend ? PdfBlendMode.Multiply : PdfBlendMode.Normal, masked ? new(picture, false, default, null) : null, default);
            var state = new GraphicsState { FillAlpha = alpha, BlendMode = group.Blend, SoftMask = group.SoftMask };
            device.BeginGroup(group);
            device.Fill(Path(1, false), false, ref state);
            device.EndGroup(group);
            const int operations = 2;
            return device.Approximated == (translucent || blend || masked ? operations : 0) && device.Skipped == 0;
        });

    /// <summary>Only supported shading fills produce shfill. All unsupported pattern paints are counted.</summary>
    [Test]
    public void SeparatesShadingAndTilingPatterns() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (tile, supported, clip, evenOdd) =>
        {
            var box = clip ? "/BBox [0 0 1 1]" : string.Empty;
            var shading = PostScriptShadingsFuzzTests.Parse(supported ? "2" : "1", $"{box} /Coords [0 0 1 1] /Function << /FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1 >>");
            var matrix = Matrix3x2.Identity;
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var device = new PostScriptContentDevice(new(output));
            using var recording = device.CreatePictureDevice(default);
            using var picture = recording.Finish();
            var paint = tile ? new PdfPatternPaint(new PatternCell(picture, null, default, matrix), matrix) : new PdfPatternPaint(shading, matrix);
            var state = new GraphicsState();
            state.Fill = state.Fill with { Pattern = paint };
            state.Stroke = state.Fill;
            var path = Path(1, false);
            device.Fill(path, evenOdd, ref state);
            device.Stroke(path, ref state);
            device.PaintShading(shading, ref state);
            var expectedSkipped = 1 + (tile || !supported ? 1 : 0) + (supported ? 0 : 1);
            return device.Approximated == 0 && device.Skipped == expectedSkipped && output.ToString().Contains("shfill", StringComparison.Ordinal) == supported;
        });

    /// <summary>The eight text modes select ink and clipping independently, and each uses the applicable paint opacity.</summary>
    [Test]
    public void GlyphModeMatchesPaintAndClip() =>
        Gen.Select(Gen.Int[0, ClipBit | PaintMask], Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (mode, strokeClear, noFill, evenOdd, blank) =>
        {
            var builder = new PdfPathBuilder { FillRule = evenOdd ? PdfPathFillRule.EvenOdd : PdfPathFillRule.Winding };
            builder.AddRect(new(0, 0, 1, 1));
            var font = new OutlineFont(builder.Detach());
            var placement = new GlyphPlacement(Matrix3x2.Identity, Matrix3x2.Identity, 1);
            var glyph = new GlyphEvent(font, blank ? ' ' : 'A', [], placement, 1, blank);
            var state = new GraphicsState { RenderMode = mode, StrokeAlpha = strokeClear ? 0 : 1 };
            state.Fill = state.Fill with { PaintsNothing = noFill };
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var device = new PostScriptContentDevice(new(output));
            device.DrawGlyph(glyph, ref state);
            var text = output.ToString();
            var paint = mode & PaintMask;
            var fill = !blank && !noFill && paint is 0 or 0x02;
            var stroke = !blank && paint is 1 or 0x02;
            var approximation = (!blank && (mode & ClipBit) != 0 ? 1 : 0) + (strokeClear && stroke ? 1 : 0);
            return text.Contains(evenOdd ? "eofill grestore" : "fill grestore", StringComparison.Ordinal) == fill
                && text.Contains("stroke grestore", StringComparison.Ordinal) == stroke && device.Approximated == approximation;
        });

    /// <summary>Unsupported patterns count once for each requested, painting glyph operation.</summary>
    [Test]
    public void GlyphPatternsAreCountedOnlyWhenTheyPaint() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (noFill, noStroke) =>
        {
            var font = new OutlineFont(Path(1, false));
            var placement = new GlyphPlacement(Matrix3x2.Identity, Matrix3x2.Identity, 1);
            var glyph = new GlyphEvent(font, 'A', "A", placement, 1, false);
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var device = new PostScriptContentDevice(new(output));
            using var recording = device.CreatePictureDevice(default);
            using var picture = recording.Finish();
            var pattern = new PdfPatternPaint(new PatternCell(picture, null, default, Matrix3x2.Identity), Matrix3x2.Identity);
            const int fillAndStroke = 2;
            var state = new GraphicsState { RenderMode = fillAndStroke };
            state.Fill = state.Fill with { Pattern = pattern, PaintsNothing = noFill };
            state.Stroke = state.Stroke with { Pattern = pattern, PaintsNothing = noStroke };
            device.DrawGlyph(glyph, ref state);
            return device.Skipped == (noFill ? 0 : 1) + (noStroke ? 0 : 1) && output.GetStringBuilder().Length == 0;
        });

    /// <summary>Builds an empty path or a closed triangle.</summary>
    /// <param name="width">The width of the triangle.</param>
    /// <param name="empty">Whether to omit its commands.</param>
    /// <returns>The path.</returns>
    private static PdfPath Path(int width, bool empty)
    {
        var path = new PdfPathBuilder();
        if (!empty)
        {
            path.MoveTo(0, 0);
            path.LineTo(width, 0);
            path.LineTo(0, 1);
            path.Close();
        }

        return path.Detach();
    }

    /// <summary>A single-byte test font with a supplied outline and a space without ink.</summary>
    /// <param name="outline">The glyph used for printable characters.</param>
    private sealed class OutlineFont(PdfPath outline) : PdfFont(new(null))
    {
        /// <inheritdoc/>
        public override int ReadCode(ReadOnlySpan<byte> bytes, out int code)
        {
            code = bytes[0];
            return 1;
        }

        /// <inheritdoc/>
        public override float GetWidth(int code) => 1;

        /// <inheritdoc/>
        public override PdfPath? GetOutline(int code) => code == ' ' ? null : outline;

        /// <inheritdoc/>
        public override int GetUnicode(int code, Span<char> destination)
        {
            destination[0] = (char)code;
            return 1;
        }
    }
}
