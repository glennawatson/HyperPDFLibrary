// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace HyperPdfLibrary.Creation;

/// <summary>Defines how one column of a table displays a field from each record.</summary>
/// <typeparam name="T">The type of record in each body row.</typeparam>
[DebuggerDisplay("PdfTableColumn: {Header}, {Alignment}")]
public sealed record PdfTableColumn<T>
{
    /// <summary>Initializes a new instance of the <see cref="PdfTableColumn{T}"/> class.</summary>
    /// <param name="header">The text in the column's header cell.</param>
    /// <param name="textSelector">Selects the cell text; a null result leaves the cell empty.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public PdfTableColumn(string header, Func<T, string?> textSelector)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(textSelector);
        Header = header;
        TextSelector = textSelector;
    }

    /// <summary>Gets the text in the column's header cell.</summary>
    public string Header { get; }

    /// <summary>Gets the selector for the body cells; a null result leaves the cell empty.</summary>
    public Func<T, string?> TextSelector { get; }

    /// <summary>Gets how the column is sized; the default sizes it to its content.</summary>
    public PdfTableColumnWidth Width { get; init; } = PdfTableColumnWidth.Auto;

    /// <summary>Gets how the header and body text line up inside the column; the default is left aligned.</summary>
    public PdfTableAlignment Alignment { get; init; }

    /// <summary>
    /// Gets an optional callback that styles each body cell after its text is formatted. It runs once per record and
    /// can use the record to pick a colour, font or other cell content. The result must occupy one row and one column.
    /// </summary>
    public Func<T, PdfTableCell, PdfTableCell>? StyleCell { get; init; }

    /// <summary>Creates a column for values such as numbers or dates formatted with invariant culture.</summary>
    /// <param name="header">The text in the column's header cell.</param>
    /// <param name="valueSelector">Selects the value to format; a null result leaves the cell empty.</param>
    /// <param name="format">The format supported by the value, or null for its general format.</param>
    /// <returns>The column with a selector that formats each value when the table is built.</returns>
    /// <exception cref="ArgumentNullException">The header or value selector is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PdfTableColumn<T> Formatted(string header, Func<T, IFormattable?> valueSelector, string? format) =>
        Formatted(header, valueSelector, format, CultureInfo.InvariantCulture);

    /// <summary>Creates a column for values such as numbers or dates with a .NET format string.</summary>
    /// <param name="header">The text in the column's header cell.</param>
    /// <param name="valueSelector">Selects the value to format; a null result leaves the cell empty.</param>
    /// <param name="format">The format supported by the value, or null for its general format.</param>
    /// <param name="formatProvider">The culture or format provider to use, or null for invariant culture.</param>
    /// <returns>The column with a selector that formats each value when the table is built.</returns>
    /// <exception cref="ArgumentNullException">The header or value selector is null.</exception>
    public static PdfTableColumn<T> Formatted(string header, Func<T, IFormattable?> valueSelector, string? format, IFormatProvider? formatProvider)
    {
        ArgumentNullException.ThrowIfNull(valueSelector);
        var provider = formatProvider ?? CultureInfo.InvariantCulture;
        return new(header, record => valueSelector(record)?.ToString(format, provider));
    }
}
