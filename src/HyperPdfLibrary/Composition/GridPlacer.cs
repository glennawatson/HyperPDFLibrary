// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>Finds the row and column of every cell of a grid, leaving out the places that cells spanning down from above already cover.</summary>
internal static class GridPlacer
{
    /// <summary>Places the cells of the first rows of a grid.</summary>
    /// <param name="grid">The grid.</param>
    /// <param name="rowCount">The number of rows to place.</param>
    /// <param name="columnCount">The number of columns.</param>
    /// <param name="warnings">Receives notes about spans that were cut short.</param>
    /// <returns>The slots, in reading order.</returns>
    internal static List<GridCellSlot> Place(PdfGrid grid, int rowCount, int columnCount, List<string> warnings)
    {
        // The row each column is covered up to, by cells of earlier rows that span down.
        var coveredTo = new int[columnCount];
        var slots = new List<GridCellSlot>();
        for (var row = 0; row < rowCount; row++)
        {
            var column = 0;
            foreach (var cell in grid.Rows[row].Cells)
            {
                while (column < columnCount && coveredTo[column] > row)
                {
                    column++;
                }

                if (column >= columnCount)
                {
                    warnings.Add($"Row {row + 1} of a grid has more cells than the grid has columns; the extra cells were left out.");
                    break;
                }

                var slot = Clip(cell, row, column, rowCount, coveredTo, warnings);
                coveredTo.AsSpan(column, slot.ColumnSpan).Fill(row + slot.RowSpan);
                slots.Add(slot);
                column += slot.ColumnSpan;
            }
        }

        return slots;
    }

    /// <summary>Cuts a cell's spans to the grid.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="row">The cell's row.</param>
    /// <param name="column">The cell's column.</param>
    /// <param name="rowCount">The number of rows.</param>
    /// <param name="coveredTo">The row each column is covered up to.</param>
    /// <param name="warnings">Receives a note when a span is cut.</param>
    /// <returns>The slot.</returns>
    private static GridCellSlot Clip(PdfGridCell cell, int row, int column, int rowCount, int[] coveredTo, List<string> warnings)
    {
        var rowSpan = Math.Clamp(cell.RowSpan, 1, rowCount - row);
        var columnSpan = Math.Clamp(cell.ColumnSpan, 1, coveredTo.Length - column);
        var obstruction = coveredTo.AsSpan(column, columnSpan).IndexOfAnyExceptInRange(0, row);
        if (obstruction >= 0)
        {
            columnSpan = obstruction;
        }

        if (rowSpan != cell.RowSpan || columnSpan != cell.ColumnSpan)
        {
            warnings.Add($"A cell at row {row + 1}, column {column + 1} of a grid exceeds the available space; its span was cut.");
        }

        return new(cell, row, column, rowSpan, columnSpan);
    }
}
