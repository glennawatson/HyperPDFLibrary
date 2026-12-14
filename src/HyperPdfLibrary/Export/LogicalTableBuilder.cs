// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>Joins table fragments, in reading order, into logical tables.</summary>
[DebuggerDisplay("LogicalTableBuilder: {_tables.Count} tables")]
internal sealed class LogicalTableBuilder
{
    /// <summary>The fewest points column edges may move by and still line up, for narrow tables.</summary>
    private const float SmallestSlack = 2F;

    /// <summary>The options.</summary>
    private readonly PdfTableReadOptions _options;

    /// <summary>The finished tables.</summary>
    private readonly List<PdfLogicalTable> _tables = [];

    /// <summary>The notes.</summary>
    private readonly List<PdfTableJoinNote> _notes = [];

    /// <summary>The cells of the table being built.</summary>
    private List<PdfLogicalTableCell> _cells = [];

    /// <summary>The table being built: its first fragment, whose header rows later fragments repeat, and the last fragment added.</summary>
    private (TableFragment First, TableFragment Last)? _open;

    /// <summary>The next row of the table being built.</summary>
    private int _nextRow;

    /// <summary>Initializes a new instance of the <see cref="LogicalTableBuilder"/> class.</summary>
    /// <param name="options">The options.</param>
    internal LogicalTableBuilder(PdfTableReadOptions options) => _options = options;

    /// <summary>Adds a fragment: to the table being built when it continues it, else as a new table.</summary>
    /// <param name="fragment">The fragment.</param>
    internal void Add(TableFragment fragment)
    {
        if (_open is { } open && Continues(open.Last, fragment))
        {
            Append(fragment, CountRepeatedHeaders(open.First, fragment));
            _open = (open.First, fragment);
            return;
        }

        Close();
        _open = (fragment, fragment);
        Append(fragment, 0);
    }

    /// <summary>Finishes the last table and gives the result.</summary>
    /// <returns>The tables and notes.</returns>
    internal PdfTableReadResult Finish()
    {
        Close();
        return new(_tables, _notes);
    }

    /// <summary>Counts the rows at the top of two fragments that hold the same text, up to a limit.</summary>
    /// <param name="first">The first fragment.</param>
    /// <param name="fragment">The second fragment.</param>
    /// <param name="limit">The most rows to compare.</param>
    /// <returns>The count.</returns>
    private static int CountMatchingRows(TableFragment first, TableFragment fragment, int limit)
    {
        var rows = Math.Min(limit, Math.Min(fragment.Table.Rows.Count, first.Table.Rows.Count));
        var count = 0;
        while (count < rows && fragment.HasSameRow(first, count))
        {
            count++;
        }

        return count;
    }

    /// <summary>Counts the rows at the top of a fragment that repeat the table's header rows.</summary>
    /// <param name="first">The table's first fragment.</param>
    /// <param name="fragment">The fragment.</param>
    /// <returns>The count.</returns>
    private static int CountRepeatedHeaders(TableFragment first, TableFragment fragment)
    {
        var headers = first.Table.HeaderRows > 0 ? first.Table.HeaderRows : 1;
        var count = CountMatchingRows(first, fragment, headers);

        // Without marked headers, only a repeated first row reads as a header; either way every header row must repeat.
        return count == headers ? count : 0;
    }

    /// <summary>Determines whether a fragment continues the one before, noting near misses.</summary>
    /// <param name="last">The fragment before.</param>
    /// <param name="next">The fragment.</param>
    /// <returns><see langword="true"/> to join them.</returns>
    private bool Continues(TableFragment last, TableFragment next)
    {
        if (!_options.JoinAcrossPages || next.PageIndex != last.PageIndex + 1)
        {
            return false;
        }

        var placed = last.IsLastOnPage && next.IsFirstOnPage;
        var sameWidth = last.ColumnCount == next.ColumnCount;
        var aligned = sameWidth && EdgesAlign(last, next);
        if (placed && aligned)
        {
            return true;
        }

        if (sameWidth && (placed || aligned))
        {
            NoteKeptApart(next.PageIndex, placed);
        }

        return false;
    }

    /// <summary>Notes a table kept apart from the one before though they have the same number of columns.</summary>
    /// <param name="pageIndex">The page the table starts on.</param>
    /// <param name="placed">Whether the tables end and start their pages, so it is their columns that differ.</param>
    private void NoteKeptApart(int pageIndex, bool placed)
    {
        var reason = placed
            ? "its columns do not line up with the table that ends the page before"
            : "other content comes between it and the table with the same columns on the page before";
        _notes.Add(new(pageIndex, $"The table on page {pageIndex + 1} was kept apart because {reason}."));
    }

    /// <summary>Determines whether two fragments' column edges line up within the tolerance.</summary>
    /// <param name="a">The first fragment.</param>
    /// <param name="b">The second fragment.</param>
    /// <returns><see langword="true"/> when every column both know lines up.</returns>
    private bool EdgesAlign(TableFragment a, TableFragment b)
    {
        var slack = Math.Max(SmallestSlack, Math.Max(a.Width, b.Width) * _options.ColumnTolerance);
        var compared = 0;
        for (var c = 0; c < a.ColumnCount; c++)
        {
            if (float.IsNaN(a.ColumnEdges[c]) || float.IsNaN(b.ColumnEdges[c]))
            {
                continue;
            }

            if (Math.Abs(a.ColumnEdges[c] - b.ColumnEdges[c]) > slack)
            {
                return false;
            }

            compared++;
        }

        return compared > 0;
    }

    /// <summary>Adds a fragment's cells, skipping its repeated header rows.</summary>
    /// <param name="fragment">The fragment.</param>
    /// <param name="skip">How many rows at the top to skip.</param>
    private void Append(TableFragment fragment, int skip)
    {
        var rows = fragment.Table.Rows;
        for (var r = skip; r < rows.Count; r++)
        {
            foreach (var cell in rows[r])
            {
                var column = fragment.Positions[cell].Column;
                var header = cell.Role == PdfSemanticRole.TableHeaderCell;

                // The spans size the grid a caller asks for, and a file may claim billions.
                var rowSpan = Math.Clamp(cell.RowSpan, 1, _options.MaximumRowSpan);
                var columnSpan = Math.Clamp(cell.ColumnSpan, 1, _options.MaximumColumns - column);
                _cells.Add(new(TableFragment.CellText(cell), _nextRow, column, rowSpan, columnSpan, header, fragment.PageIndex, cell.Bounds));
            }

            _nextRow++;
        }
    }

    /// <summary>Finishes the table being built.</summary>
    private void Close()
    {
        if (_open is not { } open)
        {
            return;
        }

        var columns = Math.Max(open.First.ColumnCount, open.Last.ColumnCount);
        _tables.Add(new(open.First.Node.Origin, columns, open.First.Table.HeaderRows, _cells));
        _cells = [];
        _open = null;
        _nextRow = 0;
    }
}
