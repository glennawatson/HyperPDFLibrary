// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks grid cell placement around row spans and at the edges of the table.</summary>
public sealed class GridPlacerFuzzTests
{
    /// <summary>A cell cannot cross a row span from above; cells later in the row still use the free columns after it.</summary>
    [Test]
    public void ColumnSpansStopAtOccupiedSlots() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (width, excessRows) =>
        {
            const int Rows = 2;
            const int Columns = 3;
            var first = new PdfGridCell([]);
            var below = new PdfGridCell([]) { ColumnSpan = Columns + width, RowSpan = excessRows ? Rows : 1 };
            var spanning = first with { RowSpan = Rows };
            var grid = new PdfGrid([], [new([first, spanning]), new([below, first, first])]);
            var warnings = new List<string>();
            var slots = GridPlacer.Place(grid, Rows, Columns, warnings);
            var taken = new bool[Rows * Columns];
            foreach (var slot in slots)
            {
                for (var r = slot.Row; r < slot.Row + slot.RowSpan; r++)
                {
                    for (var c = slot.Column; c < slot.Column + slot.ColumnSpan; c++)
                    {
                        var index = (r * Columns) + c;
                        if (taken[index])
                        {
                            return false;
                        }

                        taken[index] = true;
                    }
                }
            }

            const int ExpectedSlots = 4;
            const int ClippedAndExtra = 2;
            return slots.Count == ExpectedSlots && slots[^1].Column == Columns - 1 && slots[^1].Row == Rows - 1 && warnings.Count == ClippedAndExtra;
        });
}
