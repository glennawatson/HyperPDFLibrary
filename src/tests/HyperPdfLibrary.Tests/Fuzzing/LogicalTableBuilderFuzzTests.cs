// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the evidence used to join page fragments and discard repeated headers.</summary>
public sealed class LogicalTableBuilderFuzzTests
{
    /// <summary>The width of one column in points.</summary>
    private const int ColumnWidth = 20;

    /// <summary>Cell boundaries must survive comparison even if the text contains a unit separator.</summary>
    [Test]
    public void RepeatedHeadersHaveIdenticalCells() =>
        Gen.Select(Gen.Char['A', 'Z'], Gen.Bool, Gen.Bool).Sample(static (letter, repeat, marked) =>
        {
            string[] header = [$"{letter}\u001Fx", "y"];
            var first = Fragment(0, header, marked, 0, true, true);
            var next = Fragment(1, repeat ? header : [letter.ToString(), "x\u001Fy"], marked, 0, true, true);
            var oneCell = Fragment(1, [string.Join('\u001F', header)], marked, 0, true, true);
            var builder = new LogicalTableBuilder(PdfTableReadOptions.Default);
            builder.Add(first);
            builder.Add(next);
            var result = builder.Finish();
            var table = result.Tables.Single();
            return !first.HasSameRow(oneCell, 0) && result.Notes.Count == 0 && table.RowCount == (repeat ? 1 : 1 + 1)
                && table.HeaderRowCount == (marked ? 1 : 0) && table.FirstPage == 0 && table.LastPage == (repeat ? 0 : 1);
        });

    /// <summary>Only consecutive pages with matching column edges and no intervening content join.</summary>
    [Test]
    public void MisplacedOrMisalignedTablesStaySeparate() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (page, join, adjacent, last, first, align) =>
        {
            var nextPage = page + 1 + (adjacent ? 0 : 1);
            var builder = new LogicalTableBuilder(new() { JoinAcrossPages = join });
            builder.Add(Fragment(page, ["first"], false, 0, true, last));
            builder.Add(Fragment(nextPage, ["second"], false, align ? 0 : ColumnWidth, first, true));
            var result = builder.Finish();
            var placed = last && first;
            return join && adjacent && placed && align
                ? result.Tables.Single().ToGrid()[1][0] == "second" && result.Notes.Count == 0
                : result.Tables.Count == 1 + 1 && CorrectNote(result, join && adjacent && (placed || align), nextPage, placed);
        });

    /// <summary>Checks whether there is a note and which fact prevented the join.</summary>
    /// <param name="result">The finished tables.</param>
    /// <param name="noted">Whether to expect a note.</param>
    /// <param name="page">The page the note should name.</param>
    /// <param name="placed">Whether the two tables end and start their pages.</param>
    /// <returns>Whether the note describes the placement or column mismatch.</returns>
    private static bool CorrectNote(PdfTableReadResult result, bool noted, int page, bool placed)
    {
        if (!noted)
        {
            return result.Notes.Count == 0;
        }

        var note = result.Notes.Single();
        return note.PageIndex == page && note.Message.Contains(placed ? "columns do not line up" : "other content", StringComparison.Ordinal);
    }

    /// <summary>Makes one row with equally spaced cells.</summary>
    /// <param name="page">The page index.</param>
    /// <param name="texts">The row in reading order.</param>
    /// <param name="header">Whether these are marked headers.</param>
    /// <param name="offset">The table's left edge.</param>
    /// <param name="first">Whether the table starts the page.</param>
    /// <param name="last">Whether the table ends the page.</param>
    /// <returns>The fragment.</returns>
    private static TableFragment Fragment(int page, string[] texts, bool header, int offset, bool first, bool last)
    {
        var table = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, page);
        var row = new PdfSemanticNode(PdfSemanticRole.TableRow, PdfNodeOrigin.Tagged, page);
        table.Add(row);
        foreach (var value in texts)
        {
            var role = header ? PdfSemanticRole.TableHeaderCell : PdfSemanticRole.TableCell;
            row.Add(new(role, PdfNodeOrigin.Tagged, page) { Text = value, Bounds = new(offset, 0, offset + ColumnWidth, 1) });
            offset += ColumnWidth;
        }

        return new(table, page, first, last, PdfTableReadOptions.Default.MaximumColumns);
    }
}
