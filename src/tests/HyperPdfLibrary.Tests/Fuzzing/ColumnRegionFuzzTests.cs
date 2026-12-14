// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks allocation of a fixed text width to columns and the depth retained as they fill.</summary>
public sealed class ColumnRegionFuzzTests
{
    /// <summary>The number of columns measured.</summary>
    private const int Columns = 2;

    /// <summary>Largest permitted rounding error in page coordinates, in points.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>Positive finite weights give the same widths after rescaling, even when their sum exceeds float.MaxValue.</summary>
    [Test]
    public void WidthDependsOnShareNotItsMagnitude()
    {
        var composition = CompositionKit.Compose(CompositionKit.CreateCreator(false), CompositionKit.PageWidth);
        Gen.Select(Gen.Byte, Gen.Bool).Sample((extra, balanced) =>
        {
            var env = new LayoutEnv(composition, DateTimeOffset.UnixEpoch, false);
            var width = CompositionKit.PageWidth + extra;
            var columns = PdfColumns.Of(Columns) with { Widths = [float.MaxValue, float.MaxValue], Balance = balanced };
            ColumnRegion.Measure(env, columns, width, out var offsets, out var widths);
            var expected = (width - columns.Gap) / Columns;
            var region = new ColumnRegion(extra, columns, offsets, widths, width, balanced ? 1 : null);
            if (MathF.Abs(region.GetBottom(0) - (balanced ? width - 1 : 0)) > Tolerance || region.Count != Columns || region.Id != extra || region.Columns != columns
                || !region.Widths.AsSpan().SequenceEqual([expected, expected]) || !region.Offsets.AsSpan().SequenceEqual([0, expected + columns.Gap]))
            {
                return false;
            }

            region.Index = 1;
            region.Lowest[1] = width - extra;
            return region.InLastColumn && region.GetBottom(0) == 0 && MathF.Abs(region.GetLowest() - (width - extra)) <= Tolerance
                && MathF.Abs(region.GetContentHeight() - extra) <= Tolerance;
        });
    }

    /// <summary>Unusable geometry selects one full-width column; only an unusable weight list selects equal shares.</summary>
    [Test]
    public void InvalidGeometryHasUsableFallbacks()
    {
        var composition = CompositionKit.Compose(CompositionKit.CreateCreator(false), CompositionKit.PageWidth);
        Gen.Byte.Sample(extra =>
        {
            var env = new LayoutEnv(composition, DateTimeOffset.UnixEpoch, false);
            var width = CompositionKit.PageWidth + extra;
            foreach (var settings in new[] { new PdfColumns(0), new PdfColumns(Columns) { Gap = float.NaN }, new PdfColumns(Columns) { Gap = width } })
            {
                ColumnRegion.Measure(env, settings, width, out var offsets, out var widths);
                if (!widths.AsSpan().SequenceEqual([width]) || !offsets.AsSpan().SequenceEqual([0]))
                {
                    return false;
                }
            }

            float[]?[] weights = [null, [], [0, 1], [1, float.PositiveInfinity]];
            foreach (var shares in weights)
            {
                ColumnRegion.Measure(env, new(Columns) { Gap = -1, Widths = shares }, width, out var offsets, out var widths);
                if (!widths.AsSpan().SequenceEqual([width / Columns, width / Columns]) || MathF.Abs(offsets[^1] - widths[0]) > Tolerance)
                {
                    return false;
                }
            }

            return env.Shared.Diagnostics.Count != 0;
        });
    }
}
