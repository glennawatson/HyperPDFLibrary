// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks text visibility against paint modes, alpha, transforms and clipping paths.</summary>
public sealed class TextVisibilityFuzzTests
{
    /// <summary>The first text render mode that adds the glyph outline to the clipping path.</summary>
    private const int ClipBit = 4;

    /// <summary>The geometry and paint must both allow the glyph to mark the page.</summary>
    [Test]
    public void PaintModesRespectVisibility() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (size, fill, stroke) =>
    {
        var font = new TextTestFont(new(null), false, false);
        var glyph = new GlyphEvent(font, 0, [], default, size + 1, false);
        var state = new GraphicsState { FillAlpha = fill ? 1 : 0, StrokeAlpha = stroke ? 1 : 0 };
        var clip = new PdfRect(0, 0, 1, 1);
        bool[] modes = [fill, stroke, fill || stroke, false];
        for (var mode = 0; mode < modes.Length + ClipBit; mode++)
        {
            state.RenderMode = mode;
            if (TextVisibility.CanPaint(glyph, ref state, clip, Matrix3x2.Identity) != modes[mode % ClipBit])
            {
                return false;
            }
        }

        state.RenderMode = 0;
        state.FillAlpha = 1;
        var empty = new GlyphEvent(font, 0, [], default, 0, false);
        if (TextVisibility.CanPaint(empty, ref state, clip, Matrix3x2.Identity)
            || TextVisibility.CanPaint(glyph, ref state, default, Matrix3x2.Identity)
            || TextVisibility.CanPaint(glyph, ref state, clip, default))
        {
            return false;
        }

        state.HorizontalScaling = 0;
        return !TextVisibility.CanPaint(glyph, ref state, clip, Matrix3x2.Identity);
    });

    /// <summary>Only a non-collinear subpath clips to an area, including when a curve control point supplies its width.</summary>
    [Test]
    public void SubpathsNeedArea() => Gen.Byte.Sample(static size =>
    {
        var side = size + 1;
        var clip = new PdfRect(0, 0, side, side);
        var builder = new PdfPathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(side, 0);
        var flat = builder.Detach();
        builder.MoveTo(0, 0);
        builder.LineTo(side, side);
        builder.Close();
        var diagonal = builder.Detach();
        builder.MoveTo(0, 0);
        builder.QuadTo(side, 0, side, side);
        builder.Close();
        var curve = builder.Detach();
        var token = CancellationToken.None;
        return TextVisibility.Intersect(clip, curve, Matrix3x2.Identity, token) == clip
            && TextVisibility.Intersect(clip, flat, Matrix3x2.Identity, token).IsEmpty
            && TextVisibility.Intersect(clip, diagonal, Matrix3x2.Identity, token).IsEmpty
            && TextVisibility.Intersect(clip, PdfPath.Empty, Matrix3x2.Identity, token).IsEmpty
            && TextVisibility.Intersect(default, curve, Matrix3x2.Identity, token).IsEmpty
            && TextVisibility.Intersect(clip, curve, default, token).IsEmpty;
    });
}
