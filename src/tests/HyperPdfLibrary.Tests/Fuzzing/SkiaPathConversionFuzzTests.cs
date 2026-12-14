// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks native contour conversion and fast recognition of rectangles and single lines.</summary>
public sealed class SkiaPathConversionFuzzTests
{
    /// <summary>Only four matching corners with finite nonzero extents form a rectangular clip.</summary>
    [Test]
    public void RectangleRequiresFourMatchingEdges() => Gen.SByte.Sample(static seed =>
    {
        var left = (float)seed;
        var right = left + 1;
        var top = -left;
        var bottom = top + 1;
        foreach (var vertical in new[] { false, true })
        {
            var corners = Corners(left, top, right, bottom, vertical);
            if (!SkiaPathConversion.TryGetRectangle(new(corners, default), out var rect) || rect != new SKRect(left, top, right, bottom))
            {
                return false;
            }

            for (var i = 0; i < corners.Length - 1; i++)
            {
                var original = corners[i];
                corners[i] = original with { Point = new(original.Point.X + 1, original.Point.Y + 1) };
                if (SkiaPathConversion.TryGetRectangle(new(corners, default), out _))
                {
                    return false;
                }

                corners[i] = original with { Kind = PdfPathCommandKind.Close };
                if (SkiaPathConversion.TryGetRectangle(new(corners, default), out _))
                {
                    return false;
                }

                corners[i] = original;
            }
        }

        return !SkiaPathConversion.TryGetRectangle(PdfPath.Empty, out _)
            && !SkiaPathConversion.TryGetRectangle(new(Corners(left, top, left, bottom, false), default), out _)
            && !SkiaPathConversion.TryGetRectangle(new(Corners(left, top, right, top, false), default), out _)
            && !SkiaPathConversion.TryGetRectangle(new(Corners(float.MinValue, top, float.MaxValue, bottom, false), default), out _)
            && !SkiaPathConversion.TryGetRectangle(new(Corners(left, float.MinValue, right, float.MaxValue, false), default), out _);
    });

    /// <summary>Single lines keep their exact endpoints. Curves and degenerate segments stay as paths.</summary>
    [Test]
    public void LinesAndCurvesKeepTheirPoints() => Gen.Byte.Sample(static seed =>
    {
        var start = new PdfPoint(seed, 0);
        var move = new PdfPathCommand(PdfPathCommandKind.MoveTo, start, default, default);
        var line = move with { Kind = PdfPathCommandKind.LineTo };
        foreach (var end in new[] { new PdfPoint(seed, 1), new PdfPoint(seed + 1, 0) })
        {
            if (!SkiaPathConversion.TryGetLine(new([move, line with { Point = end }], default), out var a, out var b)
                || a != new SKPoint(start.X, start.Y) || b != new SKPoint(end.X, end.Y))
            {
                return false;
            }
        }

        using var builder = new SKPathBuilder();
        foreach (var rule in Enum.GetValues<PdfPathFillRule>())
        {
            PdfPathCommand[] commands =
            [
                move,
                line with { Point = new(seed, 1) },
                new(PdfPathCommandKind.QuadraticTo, new(1, 1), start, default),
                new(PdfPathCommandKind.CubicTo, start, new(0, 1), new(1, 0)),
                new(PdfPathCommandKind.Close, default, default, default),
                new((PdfPathCommandKind)(-1), default, default, default),
            ];
            var path = new PdfPath(commands, rule);
            using var native = SkiaPathConversion.Create(builder, path);
            if (native.FillType != (rule == PdfPathFillRule.EvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding) || native.PointCount != path.PointCount)
            {
                return false;
            }
        }

        return !SkiaPathConversion.TryGetLine(PdfPath.Empty, out _, out _) && !SkiaPathConversion.TryGetLine(new([line, line], default), out _, out _)
            && !SkiaPathConversion.TryGetLine(new([move, move], default), out _, out _) && !SkiaPathConversion.TryGetLine(new([move, line], default), out _, out _);
    });

    /// <summary>Builds a rectangle in either winding direction.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <param name="vertical">Whether to start along the vertical edge.</param>
    /// <returns>The five rectangle commands.</returns>
    private static PdfPathCommand[] Corners(float left, float top, float right, float bottom, bool vertical) =>
    [
        new(PdfPathCommandKind.MoveTo, new(left, top), default, default),
        new(PdfPathCommandKind.LineTo, vertical ? new(left, bottom) : new(right, top), default, default),
        new(PdfPathCommandKind.LineTo, new(right, bottom), default, default),
        new(PdfPathCommandKind.LineTo, vertical ? new(right, top) : new(left, bottom), default, default),
        new(PdfPathCommandKind.Close, default, default, default),
    ];
}
