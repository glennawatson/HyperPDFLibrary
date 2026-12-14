// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the geometry used to place a custom drawing on one side of a page break.</summary>
public sealed class PdfComponentPathFuzzTests
{
    /// <summary>The height of a cubic at its midpoint when both controls are the same distance from its baseline.</summary>
    private const float MidpointFactor = 0.75F;

    /// <summary>Less than one thousandth of a point for the computed turning points.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>Ends at the same height do not make a curve flat. Closing a path returns the next curve to its subpath start.</summary>
    [Test]
    public void CurvesReachTheirInteriorTurningPoints() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.SByte, Gen.SByte, Gen.Bool).Sample(static (x, y, bend, shift, afterClose) =>
        {
            var path = new PdfComponentPath().MoveTo(x, y);
            if (afterClose)
            {
                _ = path.LineTo(x, y + 1).Close();
            }

            _ = path.CurveTo(x, y + bend, x + 1, y + bend, x + 1, y);
            path.GetVerticalRange(out var low, out var high);
            var moved = path.Offset(-shift, shift);
            moved.GetVerticalRange(out var movedLow, out var movedHigh);
            var peak = y + (bend * MidpointFactor);
            return Math.Abs(low - Math.Min(y, peak)) < Tolerance && Math.Abs(high - Math.Max(afterClose ? y + 1 : y, peak)) < Tolerance
                && Math.Abs(movedLow - (low + shift)) < Tolerance && Math.Abs(movedHigh - (high + shift)) < Tolerance && moved.Count == path.Count;
        });

    /// <summary>Rectangles and ellipses use the stated bounds; paths with only a close operator have no points.</summary>
    [Test]
    public void ShapeRangesUseTheEnteredDimensions() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (x, y, width, height, ellipse) =>
        {
            var path = new PdfComponentPath().Close();
            path.GetVerticalRange(out var emptyLow, out var emptyHigh);
            _ = ellipse ? path.Ellipse(x, y, width, height) : path.Rectangle(x, y, width, height);
            path.GetVerticalRange(out var low, out var high);
            return emptyLow == 0 && emptyHigh == 0 && Math.Abs(low - (ellipse ? y - height : y)) < Tolerance && Math.Abs(high - (y + height)) < Tolerance;
        });

    /// <summary>The midpoint of two identical finite heights is always that height, even when their sum exceeds float range.</summary>
    [Test]
    public void PlacementMidpointStaysFinite() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (negative, steps) =>
        {
            var height = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(float.MaxValue) - steps);
            height = negative ? -height : height;
            return BitConverter.SingleToInt32Bits(DrawCommand.Between(height, height)) == BitConverter.SingleToInt32Bits(height) && DrawCommand.Between(-height, height) == 0;
        });
}
