// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Rendering;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks state restoration, paint operations and glyph runs directly on the text device.</summary>
public sealed class TextDeviceFuzzTests
{
    /// <summary>Filtering ignores glyphs in transparent groups or empty clips, and restores the prior state afterwards.</summary>
    [Test]
    public void ClipsAndGroupsRestoreVisibility() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (code, filter, vertical) =>
    {
        var device = new TextDevice();
        var page = new PdfPage(0, default, new(null), default);
        var state = new GraphicsState { Ctm = page.ViewerTransform };
        var font = new TextTestFont(new(null), vertical, false);
        var glyph = new GlyphEvent(font, code, "A", new(Matrix3x2.Identity, Matrix3x2.Identity, 1), 1, false);
        device.Reset(page, new(filter, false), CancellationToken.None);
        device.Restore();
        device.EndGroup(default);
        device.EndMarkedContent();
        device.BeginGroup(default);
        device.DrawGlyph(glyph, ref state);
        device.EndGroup(default);
        device.Save();
        device.Clip(PdfPath.Empty, false, Matrix3x2.Identity);
        device.DrawGlyph(glyph, ref state);
        device.Restore();
        state.FillAlpha = 0;
        device.DrawGlyph(glyph, ref state);
        state.FillAlpha = 1;
        device.DrawGlyph(glyph, ref state);
        state.HorizontalScaling = 0;
        device.DrawGlyph(glyph, ref state);
        device.Finish();
        const int AllGlyphs = 5;
        return device.Glyphs.Count == (filter ? 1 : AllGlyphs) && device.Glyphs[0].Code == code;
    });

    /// <summary>The innermost replacement applies through unmarked children, and backwards pen motion starts another run.</summary>
    [Test]
    public void NestedSpansRestoreReplacementText() => Gen.Byte.Sample(static position =>
    {
        var device = new TextDevice();
        var page = new PdfPage(0, default, new(null), default);
        var font = new TextTestFont(new(null), false, false);
        var state = new GraphicsState { Ctm = page.ViewerTransform };
        var marked = new PdfDictionary(null);
        marked.Set(KnownName.ActualText, PdfValue.FromString("replacement"u8.ToArray()));
        device.Reset(page);
        var right = Matrix3x2.CreateTranslation(position + 1, 0);
        var glyph = new GlyphEvent(font, 'x', "x", new(Matrix3x2.Identity, right, 1), 1, false);
        device.BeginMarkedContent("Span"u8, null);
        device.DrawGlyph(glyph, ref state);
        device.BeginMarkedContent("Span"u8, marked);
        device.BeginMarkedContent("Span"u8, new(null));
        device.DrawGlyph(glyph, ref state);
        var left = new GlyphEvent(font, 'y', "y", new(Matrix3x2.Identity, Matrix3x2.Identity, 1), 1, false);
        device.DrawGlyph(left, ref state);
        device.EndMarkedContent();
        device.EndMarkedContent();
        device.DrawGlyph(left, ref state);
        var above = Matrix3x2.CreateTranslation(0, position + 1);
        var nextLine = new GlyphEvent(font, 'y', "y", new(Matrix3x2.Identity, above, 1), 1, false);
        device.DrawGlyph(nextLine, ref state);
        device.Finish();
        const int RunCount = 5;
        const int BackwardsRun = 2;
        return device.Runs.Count == RunCount && device.Runs[0].Marks == TextMarks.None && device.Runs[1].Marks.ActualText == "replacement"
            && device.Runs[BackwardsRun].Marks == device.Runs[1].Marks && device.Runs[RunCount - 1].Marks == TextMarks.None;
    });

    /// <summary>Non-text paintings collect no glyphs; a reset device uses its page's backend to record nested pictures.</summary>
    [Test]
    public void NonTextPaintingDoesNotAddGlyphs() => Gen.Byte.Sample(static shade =>
    {
        var pdf = TextTestDocument.Create(string.Empty);
        pdf.Resources += " /Shading << /S << /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 1] >> >>";
        using var document = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        var page = PdfDocumentPages.GetPage(document, 0);
        var device = new TextDevice();
        var bounds = new PdfRect(0, 0, 1, 1);
        try
        {
            using var unexpected = device.CreatePictureDevice(bounds);
            return false;
        }
        catch (InvalidOperationException)
        {
            device.Reset(page);
        }

        using var recorder = device.CreatePictureDevice(bounds);
        using var picture = recorder.Finish();
        var backend = PdfDrawingServices.For(page.Dictionary).Backend;
        using var image = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [shade], 1);
        var shading = PdfShading.Parse(page.Resources!.GetDictionary(KnownName.Shading)!.Get(document.Objects.Names.Intern("S")), null)!;
        var state = new GraphicsState { Ctm = page.ViewerTransform };
        device.DrawImage(image, false, false, ref state);
        device.PaintShading(shading, ref state);
        var builder = new PdfPathBuilder();
        builder.AddRect(bounds);
        var path = builder.Detach();
        device.Fill(PdfPath.Empty, false, ref state);
        device.Fill(path, false, ref state);
        device.Stroke(path, ref state);
        state.Fill = state.Fill with { PaintsNothing = true };
        device.Fill(path, false, ref state);
        state.Fill = ColorState.Black with { Pattern = new(shading, Matrix3x2.Identity) };
        device.Fill(path, false, ref state);
        var font = new TextTestFont(page.Dictionary, false, false);
        var glyph = new GlyphEvent(font, 'A', "A", new(Matrix3x2.Identity, Matrix3x2.Identity, 1), 1, false);
        var marks = device.Marks.Count;
        device.DrawGlyph(glyph, ref state);
        device.Finish();
        return marks == 1 + 1 && device.Glyphs.Count == 1 && device.Runs[0].FillColor == 0;
    });
}
