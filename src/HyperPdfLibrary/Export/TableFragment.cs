// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>The part of a table that one page holds, with the facts needed to join it to its neighbours.</summary>
[DebuggerDisplay("TableFragment: page {PageIndex}, {Table.Rows.Count} rows, {ColumnCount} columns")]
internal sealed class TableFragment
{
    /// <summary>Initializes a new instance of the <see cref="TableFragment"/> class.</summary>
    /// <param name="node">The table node.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="first">Whether the table is the first content on its page.</param>
    /// <param name="last">Whether the table is the last content on its page.</param>
    /// <param name="maximumColumns">The most columns the table is read as having.</param>
    internal TableFragment(PdfSemanticNode node, int pageIndex, bool first, bool last, int maximumColumns)
    {
        Node = node;
        PageIndex = pageIndex;
        IsFirstOnPage = first;
        IsLastOnPage = last;
        Table = new(node);
        Positions = PlaceCells(Table, maximumColumns, out var columns);
        ColumnCount = columns;
        ColumnEdges = FindEdges(Table, Positions, columns);
    }

    /// <summary>Gets the table node.</summary>
    internal PdfSemanticNode Node { get; }

    /// <summary>Gets the page.</summary>
    internal int PageIndex { get; }

    /// <summary>Gets a value indicating whether the table is the first content on its page.</summary>
    internal bool IsFirstOnPage { get; }

    /// <summary>Gets a value indicating whether the table is the last content on its page.</summary>
    internal bool IsLastOnPage { get; }

    /// <summary>Gets the table's rows.</summary>
    internal SemanticTable Table { get; }

    /// <summary>Gets each cell's row and column in the fragment.</summary>
    internal Dictionary<PdfSemanticNode, (int Row, int Column)> Positions { get; }

    /// <summary>Gets the number of columns.</summary>
    internal int ColumnCount { get; }

    /// <summary>Gets the left edge of each column, or <see cref="float.NaN"/> for a column no single cell starts.</summary>
    internal float[] ColumnEdges { get; }

    /// <summary>Gets the table's width.</summary>
    internal float Width => Node.Bounds.Width;

    /// <summary>Gets a cell's text as read, without surrounding spacing.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string CellText(PdfSemanticNode cell) => SemanticInline.PlainText(cell).Trim();

    /// <summary>Compares the cells individually so text inside one cell cannot stand in for a cell boundary.</summary>
    /// <param name="other">The fragment to compare.</param>
    /// <param name="row">The row.</param>
    /// <returns>Whether both rows have the same sequence of cell texts.</returns>
    internal bool HasSameRow(TableFragment other, int row)
    {
        var cells = Table.Rows[row];
        var compare = other.Table.Rows[row];
        if (cells.Count != compare.Count)
        {
            return false;
        }

        for (var i = 0; i < cells.Count; i++)
        {
            if (CellText(cells[i]) != CellText(compare[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gives each cell its row and column: the reader's when it set them, else counted along the row.</summary>
    /// <param name="table">The table.</param>
    /// <param name="maximumColumns">The most columns.</param>
    /// <param name="columns">The number of columns.</param>
    /// <returns>The positions.</returns>
    private static Dictionary<PdfSemanticNode, (int Row, int Column)> PlaceCells(SemanticTable table, int maximumColumns, out int columns)
    {
        var positions = new Dictionary<PdfSemanticNode, (int Row, int Column)>();
        columns = 0;
        for (var r = 0; r < table.Rows.Count; r++)
        {
            var next = 0;
            foreach (var cell in table.Rows[r])
            {
                // A file may claim spans of billions, and the columns size arrays, so cells past the limit share the last one.
                var column = Math.Min(cell.Column >= 0 ? cell.Column : next, maximumColumns - 1);
                positions[cell] = (r, column);
                next = column + Math.Clamp(cell.ColumnSpan, 1, maximumColumns - column);
                columns = Math.Max(columns, next);
            }
        }

        return positions;
    }

    /// <summary>Finds the left edge of each column from the cells that start it and cover one column.</summary>
    /// <param name="table">The table.</param>
    /// <param name="positions">The cells' positions.</param>
    /// <param name="columns">The number of columns.</param>
    /// <returns>The edges.</returns>
    private static float[] FindEdges(SemanticTable table, Dictionary<PdfSemanticNode, (int Row, int Column)> positions, int columns)
    {
        var edges = new float[columns];
        Array.Fill(edges, float.NaN);
        foreach (var row in table.Rows)
        {
            foreach (var cell in row)
            {
                var column = positions[cell].Column;
                if (cell.ColumnSpan <= 1 && cell.Bounds != default && (float.IsNaN(edges[column]) || cell.Bounds.Left < edges[column]))
                {
                    edges[column] = cell.Bounds.Left;
                }
            }
        }

        return edges;
    }
}
