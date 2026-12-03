// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>A table read from one or more pages, joined into one, with its repeated headers removed.</summary>
[DebuggerDisplay("PdfLogicalTable: {RowCount} rows, {ColumnCount} columns, pages {FirstPage}-{LastPage}")]
public sealed class PdfLogicalTable
{
    /// <summary>The characters that make a delimited field need quotes.</summary>
    private const string QuotedCharacters = "\"\r\n";

    /// <summary>Initializes a new instance of the <see cref="PdfLogicalTable"/> class.</summary>
    /// <param name="origin">Whether the table came from tags, inference or text recognition.</param>
    /// <param name="columnCount">The number of columns.</param>
    /// <param name="headerRowCount">The number of header rows at the top.</param>
    /// <param name="cells">The cells, in row order.</param>
    internal PdfLogicalTable(PdfNodeOrigin origin, int columnCount, int headerRowCount, IReadOnlyList<PdfLogicalTableCell> cells)
    {
        Origin = origin;
        ColumnCount = columnCount;
        HeaderRowCount = headerRowCount;
        Cells = cells;
        FirstPage = -1;
        LastPage = -1;
        foreach (var cell in cells)
        {
            RowCount = Math.Max(RowCount, cell.Row + cell.RowSpan);
            FirstPage = FirstPage < 0 ? cell.PageIndex : Math.Min(FirstPage, cell.PageIndex);
            LastPage = Math.Max(LastPage, cell.PageIndex);
        }
    }

    /// <summary>Gets whether the table came from tags, inference or text recognition.</summary>
    public PdfNodeOrigin Origin { get; }

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount { get; }

    /// <summary>Gets the number of rows, counting each header row once.</summary>
    public int RowCount { get; }

    /// <summary>Gets the number of header rows at the top.</summary>
    public int HeaderRowCount { get; }

    /// <summary>Gets the cells in row order, each with its page and bounds.</summary>
    public IReadOnlyList<PdfLogicalTableCell> Cells { get; }

    /// <summary>Gets the zero based page the table starts on.</summary>
    public int FirstPage { get; }

    /// <summary>Gets the zero based page the table ends on.</summary>
    public int LastPage { get; }

    /// <summary>Gets the table as a grid of text, a merged cell's text in its top left place and the places it covers empty.</summary>
    /// <returns>The rows.</returns>
    public string[][] ToGrid()
    {
        var grid = new string[RowCount][];
        for (var r = 0; r < grid.Length; r++)
        {
            grid[r] = new string[ColumnCount];
            Array.Fill(grid[r], string.Empty);
        }

        foreach (var cell in Cells)
        {
            if (cell.Row < RowCount && cell.Column < ColumnCount)
            {
                grid[cell.Row][cell.Column] = cell.Text;
            }
        }

        return grid;
    }

    /// <summary>Gets the table as comma-separated values, following RFC 4180.</summary>
    /// <returns>The text, with CR LF line ends.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ToCsv() => ToDelimited(',');

    /// <summary>Gets the table as tab-separated values.</summary>
    /// <returns>The text, with CR LF line ends.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ToTsv() => ToDelimited('\t');

    /// <summary>Gets the table as delimited text: fields holding the separator, a quote or a line end are quoted, and quotes doubled.</summary>
    /// <param name="separator">The field separator.</param>
    /// <returns>The text, with CR LF line ends.</returns>
    /// <exception cref="ArgumentException"><paramref name="separator"/> is a quote or a line end.</exception>
    public string ToDelimited(char separator)
    {
        if (QuotedCharacters.Contains(separator, StringComparison.Ordinal))
        {
            throw new ArgumentException("The separator cannot be a quote or a line end.", nameof(separator));
        }

        var output = new StringBuilder();
        foreach (var row in ToGrid())
        {
            for (var c = 0; c < row.Length; c++)
            {
                _ = c > 0 ? output.Append(separator) : output;
                AppendField(row[c], separator, output);
            }

            _ = output.Append("\r\n");
        }

        return output.ToString();
    }

    /// <summary>Appends a field, quoted when it needs to be.</summary>
    /// <param name="field">The field.</param>
    /// <param name="separator">The field separator.</param>
    /// <param name="output">Receives the field.</param>
    private static void AppendField(string field, char separator, StringBuilder output)
    {
        if (!field.Contains(separator, StringComparison.Ordinal) && field.AsSpan().IndexOfAny(QuotedCharacters) < 0)
        {
            _ = output.Append(field);
            return;
        }

        _ = output.Append('"').Append(field.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
    }
}
