// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the horizontal frames and outer edges that distinguish ruled tables from other drawings.</summary>
public sealed class LayoutRuledTablesFuzzTests
{
    /// <summary>The distance between grid edges.</summary>
    private const int Pitch = 10;

    /// <summary>With a vertical divider but only half a horizontal divider, exactly one column spans the two rows.</summary>
    [Test]
    public void HalfWidthRulingJoinsOnlyOneColumn() =>
        Gen.Select(Gen.Bool, Gen.Int[Pitch, Pitch + Pitch]).Sample(static (left, size) =>
        {
            float[] edges = [0, size, size + size];
            var start = left ? 0 : size;
            LayoutRuling[] rulings = [new(new(size, 0, size, size + size), false), new(new(start, size, start + size, size), true)];
            var anchors = LayoutRuledTables.Anchors(rulings, edges, edges);
            const int lowerLeft = 2;
            const int lowerRight = 3;
            return anchors[0] == 0 && anchors[1] == 1 && anchors[lowerLeft] == (left ? lowerLeft : 0) && anchors[lowerRight] == (left ? 1 : lowerRight);
        });

    /// <summary>Horizontal lines without several vertical edges frame text for the alignment pass. A grid with no text is not itself a table.</summary>
    [Test]
    public void SparseRulingsAreFramesNotTables() =>
        Gen.Select(Gen.Int[0, LayoutRuledTables.MinRulings], Gen.Int[0, LayoutRuledTables.MinRulings], Gen.Bool).Sample(static (rows, columns, existing) =>
        {
            List<LayoutRuling> rulings = [];
            for (var row = 0; row < rows; row++)
            {
                var y = row * Pitch;
                rulings.Add(new(new(0, y, Pitch * LayoutRuledTables.MinRulings, y + 1), true));
            }

            for (var column = 0; column < columns; column++)
            {
                var x = column * Pitch;
                rulings.Add(new(new(x, 0, x + 1, Pitch * LayoutRuledTables.MinRulings), false));
            }

            List<LayoutTable>? tables = null;
            List<PdfViewerRect>? frames = existing ? [] : null;
            var count = 0;
            LayoutRuledTables.Examine(rulings.ToArray(), new(string.Empty, [], []), ref count, ref tables, ref frames);
            return count == 0 && tables is null && (frames?.Count ?? 0) == (rows >= LayoutRuledTables.MinRulings && columns <= 1 ? 1 : 0);
        });
}
