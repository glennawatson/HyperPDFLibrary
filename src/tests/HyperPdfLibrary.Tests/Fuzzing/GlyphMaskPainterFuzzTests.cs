// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks native outline and image glyph masks on a real pixel canvas.</summary>
public sealed class GlyphMaskPainterFuzzTests
{
    /// <summary>The sides of the canvas and of the square glyph.</summary>
    private const int Side = 16;

    /// <summary>Cached glyph draws preserve fill colour and shape, including a change of canvas or matrix.</summary>
    [Test]
    public void ImageAndOutlineMasksColorTheCentre() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (red, allowLcd) =>
    {
        const int glyphSide = Side / 2;
        const int centre = glyphSide / 2;
        using var shape = new SKBitmap(glyphSide, glyphSide);
        shape.Erase(SKColors.White);
        using var image = SKImage.FromBitmap(shape);
        using var builder = new SKPathBuilder();
        builder.AddRect(SKRect.Create(glyphSide, glyphSide));
        using var path = builder.Detach();
        using var first = new SKBitmap(Side, Side);
        using var second = new SKBitmap(Side, Side);
        using var a = new SKCanvas(first);
        using var b = new SKCanvas(second);
        using var painter = new GlyphMaskPainter(new());
        var imageGlyph = new GlyphMaskGlyph<ImageMaskSource>(image, red, new(image, default), Matrix3x2.Identity);
        var outline = new GlyphMaskGlyph<OutlineMaskSource>(path, red, new(path), Matrix3x2.Identity);
        foreach (var edges in Enum.GetValues<PdfTextEdges>())
        {
            var color = new SKColor(red, 0, 1);
            var style = new GlyphMaskStyle(new() { TextEdges = edges, TextContrast = red % (PdfRenderQuality.MaxTextContrast + 1) }, color, SKBlendMode.SrcOver, allowLcd);
            a.Clear(SKColors.White);
            b.Clear(SKColors.White);
            if (!painter.TryDraw(a, SKMatrix.Identity, outline, style) || !painter.TryDraw(b, SKMatrix.Identity, imageGlyph, style)
                || first.GetPixel(centre, centre) != color || second.GetPixel(centre, centre) != color
                || first.GetPixel(Side - 1, Side - 1) != SKColors.White)
            {
                return false;
            }

            var moved = SKMatrix.CreateTranslation(1, 1);
            var opaque = style with { Color = SKColors.Black, AllowLcd = false };
            if (!painter.TryDraw(b, moved, outline, opaque) || !painter.TryDraw(b, moved, outline, opaque with { Blend = SKBlendMode.Src })
                || !painter.TryDraw(b, moved, outline, opaque with { Blend = SKBlendMode.Src }))
            {
                return false;
            }

            painter.ForgetMatrix();
        }

        using var empty = new SKPath();
        var blank = new GlyphMaskGlyph<OutlineMaskSource>(empty, red, new(empty), Matrix3x2.Identity);
        var normal = new GlyphMaskStyle(PdfRenderQuality.Default, SKColors.Black, SKBlendMode.SrcOver, false);
        return painter.TryDraw(a, SKMatrix.Identity, blank, normal) && !painter.TryDraw(a, SKMatrix.Identity, blank with { ToDevice = default }, normal)
            && !painter.TryDraw(a, SKMatrix.Identity, outline with { ToDevice = Matrix3x2.CreateScale(GlyphMaskRaster.MaxSide, 1) }, normal)
            && !painter.TryDraw(a, SKMatrix.Identity, outline with { ToDevice = Matrix3x2.CreateScale(1, GlyphMaskRaster.MaxSide) }, normal);
    });

    /// <summary>Mask origins must fit integers and padded extents must fit the scratch bitmap.</summary>
    [Test]
    public void PaddedExtentsStayRepresentable() => Gen.SByte.Sample(static origin =>
    {
        const int max = GlyphMaskRaster.MaxSide;
        return GlyphMaskRaster.TryGetExtent(origin, origin + max - 1 - 1, out var left, out var size) && left == origin - 1 && size == max
            && !GlyphMaskRaster.TryGetExtent(origin, origin + max, out _, out _) && !GlyphMaskRaster.TryGetExtent(origin, origin - max, out _, out _)
            && !GlyphMaskRaster.TryGetExtent(float.MaxValue, float.MaxValue, out _, out _) && !GlyphMaskRaster.TryGetExtent(float.MinValue, origin, out _, out _);
    });

    /// <summary>Contrast leaves black and white fixed and never lightens a partly covered pixel.</summary>
    [Test]
    public void ContrastChangesOnlyIntermediateCoverage() => Gen.Byte.Sample(static value =>
    {
        byte[] levels = [0, value, byte.MaxValue];
        for (var contrast = -1; contrast <= PdfRenderQuality.MaxTextContrast + 1; contrast++)
        {
            var sample = levels.ToArray();
            GlyphMaskContrast.Apply(sample, contrast);
            if (sample[0] != 0 || sample[^1] != byte.MaxValue || sample[1] < value
                || ((contrast <= 0 || contrast > PdfRenderQuality.MaxTextContrast) && sample[1] != value))
            {
                return false;
            }
        }

        return true;
    });
}
