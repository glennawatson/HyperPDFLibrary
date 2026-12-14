// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks run ordering, stable ties and the fallback for non-horizontal writing.</summary>
public sealed class TextLayoutOrderFuzzTests
{
    /// <summary>Number of distinct row and column positions.</summary>
    private const int GridSize = 4;

    /// <summary>Enough runs to exercise comparisons across and within rows.</summary>
    private const int MaximumRuns = 30;

    /// <summary>Horizontal runs on integer baselines sort by decreasing row then increasing column, with stable ties.</summary>
    [Test]
    public void HorizontalRowsSortStably() => Gen.Byte.Array[0, MaximumRuns].Sample(static positions =>
    {
        var font = new TextTestFont(new(null), false, false);
        var runs = positions.Select((position, index) =>
        {
            var matrix = Matrix3x2.CreateTranslation(position % GridSize, (position / GridSize) % GridSize);
            return new TextRun(font, 1, 0, matrix, index, 1, default, 0, 0);
        }).ToArray();
        var expected = runs.OrderByDescending(static run => run.Matrix.M32).ThenBy(static run => run.Matrix.M31).ToArray();
        TextLayoutOrder.Sort(runs);
        return expected.SequenceEqual(runs);
    });

    /// <summary>Vertical fonts, backwards runs and angled runs preserve the order in which text was drawn.</summary>
    [Test]
    public void NonhorizontalTextKeepsDrawingOrder() => Gen.Byte.Sample(static origin =>
    {
        var normal = new TextTestFont(new(null), false, false);
        var vertical = new TextTestFont(new(null), true, false);
        var first = new TextRun(normal, 1, 0, Matrix3x2.Identity, 0, 1, default, 0, 0);
        var last = first with { Matrix = Matrix3x2.CreateTranslation(-1, origin + 1), FirstGlyph = 1 };
        foreach (var unusual in new[] { last with { Font = vertical }, last with { FontSize = -1 }, last with { Matrix = last.Matrix with { M12 = 1 } } })
        {
            TextRun[] runs = [first, unusual];
            TextLayoutOrder.Sort(runs);
            if (runs[0] != first || runs[1] != unusual)
            {
                return false;
            }
        }

        foreach (var length in new[] { 0F, float.PositiveInfinity, float.NaN })
        {
            var frame = TextRunFrame.Of(first with { Matrix = Matrix3x2.Identity with { M11 = length } });
            if (frame.Axis != Vector2.UnitX || !TextGeometry.Same(frame.Em, 1))
            {
                return false;
            }
        }

        return true;
    });
}
