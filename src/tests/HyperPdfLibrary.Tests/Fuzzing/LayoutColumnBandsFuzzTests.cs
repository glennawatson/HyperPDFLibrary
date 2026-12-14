// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks column inference when paragraphs, spanning headings and illustrations share a page.</summary>
public sealed class LayoutColumnBandsFuzzTests
{
    /// <summary>The width of each column.</summary>
    private const int Width = 8;

    /// <summary>The gap between columns.</summary>
    private const int Gap = 16;

    /// <summary>A broad heading touches both narrow columns but cannot join them. Images do not seed columns.</summary>
    [Test]
    public void HeadingDoesNotCollapseSeparateColumns() =>
        Gen.Select(Gen.Short, Gen.Bool).Sample(static (x, reverse) =>
        {
            var right = x + Width + Gap;
            LayoutLine[] lines =
            [
                new(0, 1, new(right, 0, right + Width, 1)),
                new(0, 1, new(x, 0, x + Width, 1)),
                new(0, 1, new(x, 0, right + Width, 1)),
                new(0, 1, new(x - 1, 0, x + Width, 1)),
                new(0, 0, new(right + Gap, 0, right + Gap + Width, 1), LayoutLineKind.Image, 0),
            ];
            if (reverse)
            {
                Array.Reverse(lines);
            }

            var bands = new ColumnBand[lines.Length];
            var count = LayoutColumnBands.Find(lines, bands);
            ColumnBand[] expected = [new(x - 1, x + Width), new(right, right + Width)];
            return bands.AsSpan(0, count).SequenceEqual(expected);
        });

    /// <summary>With no overlap both searches choose the nearest column, preferring the first on a tie.</summary>
    [Test]
    public void NearestColumnBreaksTiesToTheLeft() =>
        Gen.Short.Sample(static x =>
        {
            var right = x + Gap;
            ColumnBand[] bands = [new(x, x + Width), new(right, right + Width)];
            var middle = x + ((Gap + Width) / LayoutGeometry.Halves);
            var point = new PdfViewerRect(middle, 0, middle, 1);
            var next = new PdfViewerRect(middle + 1, 0, middle + 1, 1);
            var both = new PdfViewerRect(x, 0, right + Width, 1);
            return LayoutColumnBands.First(bands, point) == 0 && LayoutColumnBands.Last(bands, point) == 0
                && LayoutColumnBands.First(bands, next) == 1 && LayoutColumnBands.Last(bands, next) == 1
                && LayoutColumnBands.First(bands, both) == 0 && LayoutColumnBands.Last(bands, both) == 1;
        });
}
