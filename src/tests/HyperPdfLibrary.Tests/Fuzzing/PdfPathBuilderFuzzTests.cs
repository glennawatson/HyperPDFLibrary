// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks path ownership, geometry and control-point order across builder operations.</summary>
public sealed class PdfPathBuilderFuzzTests
{
    /// <summary>Moving, drawing a line and adding quadratic and cubic curves uses seven points.</summary>
    private const int ContourPoints = 7;

    /// <summary>Appending with a matrix is equivalent to transforming a detached copy or transforming the builder.</summary>
    [Test]
    public void TransformedCopiesPreserveCommandsAndBounds() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (x, y, evenOdd) =>
    {
        var fill = evenOdd ? PdfPathFillRule.EvenOdd : PdfPathFillRule.Winding;
        var builder = new PdfPathBuilder { FillRule = fill };
        builder.MoveTo(x, y);
        builder.LineTo(x + 1, y - 1);
        builder.QuadTo(x - 1, y + 1, x, y);
        builder.CubicTo(x + 1, y - 1, x - 1, y + 1, x, y);
        builder.Close();
        var path = builder.Detach();
        var empty = builder.Detach().Transform(Matrix3x2.Identity);
        var matrix = Matrix3x2.CreateScale(-1, 1) * Matrix3x2.CreateTranslation(x, y);
        var transformed = path.Transform(matrix);
        builder.AddPath(path, matrix);
        var appended = builder.Detach();
        builder.AddPath(path);
        builder.Transform(matrix);
        var lent = builder.Lend(new());
        return empty.IsEmpty && empty.FillRule == fill && empty.PointCount == 0 && path.PointCount == ContourPoints && !path.IsEmpty
            && path.Bounds == new PdfRect(x - 1, y - 1, x + 1, y + 1)
            && transformed.Bounds == matrix.MapRect(path.Bounds) && transformed.FillRule == fill
            && appended.Commands.SequenceEqual(transformed.Commands) && lent.Commands.SequenceEqual(appended.Commands)
            && transformed.Commands[0].Point == new PdfPoint(0, y + y) && transformed.Commands[^1].Kind == PdfPathCommandKind.Close;
    });

    /// <summary>Adding a rectangle uses the four corners of its inflated bounds and closes the contour.</summary>
    [Test]
    public void RectangleCommandsMatchInflatedBounds() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (width, height, swap) =>
    {
        var rect = PdfRect.Create(-width, -height, width, height);
        var expanded = rect.Inflate(1, 1);
        var path = new PdfPathBuilder { FillRule = PdfPathFillRule.EvenOdd };
        path.Reset();
        path.AddRect(expanded);
        var measured = path.Detach();
        var from = new PdfPoint(rect.Left, rect.Top);
        var to = swap ? new PdfPoint(rect.Right, rect.Top) : new PdfPoint(rect.Left, rect.Bottom);
        return measured.FillRule == PdfPathFillRule.Winding && measured.Bounds == expanded && !expanded.IsEmpty && PdfRect.Empty.IsEmpty
            && rect.IsEmpty == (width == 0 || height == 0) && Math.Abs(rect.Width - width) < float.Epsilon && Math.Abs(rect.Height - height) < float.Epsilon
            && Math.Abs(PdfPoint.Distance(from, to) - (swap ? width : height)) < float.Epsilon;
    });
}
