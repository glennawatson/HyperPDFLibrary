// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Skia.Fonts;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph coordinate conversion and the commands produced for native curves.</summary>
public sealed class SkiaFontOutlineFuzzTests
{
    /// <summary>A weight below one produces a rational quadratic rather than an ordinary quadratic.</summary>
    private const float ConicWeight = 0.75F;

    /// <summary>The last curve precedes the closing command.</summary>
    private const int Penultimate = 2;

    /// <summary>Checks endpoints, controls, the conic endpoint and the closing command after reflecting the vertical axis.</summary>
    [Test]
    public void ContourCommandsKeepTheirOrderAndReflectY() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (x, y, evenOdd) =>
        {
            using var native = new SKPathBuilder { FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
            native.MoveTo(x, y);
            native.LineTo(x + 1, y);
            native.QuadTo(x, y + 1, x, y);
            native.CubicTo(x - 1, y, x, y - 1, x + 1, y);
            native.ConicTo(x + 1, y + 1, x, y + 1, ConicWeight);
            native.Close();
            using var path = native.Detach();
            var outline = SkiaFontOutline.Convert(path);
            var commands = outline.Commands;
            PdfPathCommand[] prefix =
            [
                new(PdfPathCommandKind.MoveTo, new(x, -y), default, default),
                new(PdfPathCommandKind.LineTo, new(x + 1, -y), default, default),
                new(PdfPathCommandKind.QuadraticTo, new(x, -y), new(x, -y - 1), default),
                new(PdfPathCommandKind.CubicTo, new(x + 1, -y), new(x - 1, -y), new(x, 1 - y)),
            ];
            foreach (var segment in commands[prefix.Length..^1])
            {
                if (segment.Kind != PdfPathCommandKind.QuadraticTo)
                {
                    return false;
                }
            }

            return SkiaFontOutline.Convert(null) is null && outline.FillRule == (evenOdd ? PdfPathFillRule.EvenOdd : PdfPathFillRule.Winding)
                && commands.StartsWith(prefix)
                && commands[^Penultimate].Point == new PdfPoint(x, -y - 1)
                && commands[^1].Kind == PdfPathCommandKind.Close;
        });
}
