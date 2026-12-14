// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks channel, coordinate and blend-mode mappings at the native drawing boundary.</summary>
public sealed class SkiaConversionsFuzzTests
{
    /// <summary>Coordinate conversions preserve the row-vector transform, sRGB channels and edge order.</summary>
    [Test]
    public void NativeCoordinatesAndColoursMatch() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (x, y) =>
    {
        var rect = new PdfRect(-x, -y, x, y);
        var matrix = new Matrix3x2(x, y, -y, x, 1, -1);
        var expected = Vector2.Transform(new(x, y), matrix);
        var color = ColorState.Black with { Rgb = (uint)((x << 0x10) | y) };
        return SkiaConversions.ToSkRect(rect) == new SKRect(-x, -y, x, y) && SkiaConversions.ToPdfRect(SkiaConversions.ToSkRect(rect)) == rect
            && SkiaConversions.ToSkMatrix(matrix).MapPoint(x, y) == new SKPoint(expected.X, expected.Y)
            && SkiaConversions.ToSkColor(color, y / (float)byte.MaxValue) == new SKColor(x, 0, y, y);
    });

    /// <summary>Every named artistic blend mode has its native counterpart. Normal and unknown modes composite source over destination.</summary>
    [Test]
    public void NativeBlendModes() => Gen.Byte.Sample(static seed =>
    {
        var modes = Enum.GetValues<PdfBlendMode>();
        for (var i = 0; i < modes.Length; i++)
        {
            var mode = modes[(i + seed) % modes.Length];
            var expected = mode == PdfBlendMode.Normal ? SKBlendMode.SrcOver : Enum.Parse<SKBlendMode>(mode.ToString());
            if (SkiaConversions.ToSkBlend(mode) != expected)
            {
                return false;
            }
        }

        return SkiaConversions.ToSkBlend((PdfBlendMode)(-1)) == SKBlendMode.SrcOver;
    });
}
