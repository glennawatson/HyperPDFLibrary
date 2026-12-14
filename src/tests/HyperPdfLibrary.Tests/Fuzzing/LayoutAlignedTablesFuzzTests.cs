// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when a two-column block of text is promoted to a table.</summary>
public sealed class LayoutAlignedTablesFuzzTests
{
    /// <summary>The space between column starts.</summary>
    private const int ColumnPitch = 20;

    /// <summary>The height of the text on a row.</summary>
    private const int RowHeight = 5;

    /// <summary>The smallest number of unframed rows accepted.</summary>
    private const int PlainRows = 3;

    /// <summary>A drawing between rows of text cannot become a cell of an inferred text table.</summary>
    [Test]
    public void ARunCannotCrossADrawing() =>
        Gen.Select(Gen.OneOf(LayoutLineKind.Image, LayoutLineKind.Table), Gen.Int[1, RowHeight]).Sample(static (drawing, height) =>
        {
            LayoutLine[] lines =
            [
                new(0, 1, new(0, 0, 1, height)), new(1, 1, new(ColumnPitch, 0, ColumnPitch + 1, height)),
                new(-1, 0, new(0, height, ColumnPitch, height + 1), drawing, 0),
                new(0, 1, new(0, height + 1, 1, height + height + 1)), new(1, 1, new(ColumnPitch, height + 1, ColumnPitch + 1, height + height + 1)),
            ];
            var count = lines.Length;
            List<LayoutTable>? tables = null;
            LayoutAlignedTables.Find("1", [], lines, ref count, height, null, ref tables);
            return count == lines.Length && tables is null;
        });

    /// <summary>Numeric columns distinguish tables from running text. A frame can also identify a short table, but not overlapping or tightly packed text.</summary>
    [Test]
    public void ColumnsNeedRoomBetweenThem() =>
        Gen.Select(Gen.Int[1, PlainRows], Gen.Bool, Gen.Bool, Gen.OneOf(0, 1, ColumnPitch - 1, ColumnPitch + 1), Gen.Bool).Sample(static (rows, frame, numeric, width, inBounds) =>
        {
            const int columns = 2;
            var count = columns * rows;
            var lines = new LayoutLine[count];
            var items = new LayoutItem[count];
            for (var i = 0; i < count; i++)
            {
                var left = i % columns * ColumnPitch;
                var top = i / columns * (RowHeight + 1);
                var bounds = new PdfViewerRect(left, top, left + Math.Max(1, width), top + RowHeight);
                lines[i] = new(i, 1, bounds);
                items[i] = new(bounds, i, 0, 1);
            }

            List<PdfViewerRect>? frames = frame ? [inBounds ? new(0, 0, ColumnPitch * columns, ColumnPitch) : new(-ColumnPitch, -ColumnPitch, -1, -1)] : null;
            List<LayoutTable>? tables = null;
            LayoutAlignedTables.Find(numeric ? "4" : "x", items, lines, ref count, RowHeight, frames, ref tables);
            var framed = frame && inBounds;
            var expected = rows >= (framed ? columns : PlainRows) && (framed || numeric) && width <= 1;
            return expected ? count == 1 && tables is [{ Rows: var measuredRows, Columns: columns }] && measuredRows == rows : tables is null && count == rows * columns;
        });
}
