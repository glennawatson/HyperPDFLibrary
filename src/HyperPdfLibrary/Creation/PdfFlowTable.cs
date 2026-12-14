// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// A table. The flow measures the cells, wraps their text to the columns, starts new pages when a row does not fit and
/// repeats the header rows on every page the table runs onto. A row that is taller than a page continues on the next page.
/// In a tagged document the table becomes <c>Table</c>, <c>TR</c>, <c>TH</c> and <c>TD</c>; the repeated headers and the
/// borders are artifacts.
/// </summary>
/// <param name="Rows">The rows from top to bottom; the first <see cref="HeaderRows"/> are header rows.</param>
/// <remarks>
/// <para>
/// By default (<see cref="FillAvailableWidth"/> is <see langword="false"/> and no proportional columns are configured),
/// automatic columns shrink to fit their widest unwrapped line plus cell padding, only sharing or scaling down when the
/// table would exceed the page's available content width (<c>PageWidth - 2 * Margin</c>). Set
/// <see cref="FillAvailableWidth"/> to <see langword="true"/> or configure <see cref="ColumnSizing"/> with
/// <see cref="PdfTableColumnWidth.Proportional(float)"/> / <see cref="PdfTableColumnWidth.Relative(float)"/> weights so the
/// table expands across the full available content width.
/// </para>
/// <para>
/// Each row's height is at least its effective single-line pitch plus top and bottom <see cref="CellPadding"/>, taking into
/// account cell-level <see cref="PdfTableCell.FontSize"/> overrides and optional <see cref="PdfTableRow.Height"/> minimums.
/// </para>
/// </remarks>
[DebuggerDisplay("PdfFlowTable: {Rows.Count} rows, {HeaderRows} header rows")]
public sealed record PdfFlowTable(IReadOnlyList<PdfTableRow> Rows) : PdfFlowBlock
{
    /// <summary>The default cell padding in points.</summary>
    internal const float DefaultPadding = 4F;

    /// <summary>The default border width in points.</summary>
    private const float DefaultBorderWidth = 0.5F;

    /// <summary>The default last column a spanning cell may reach.</summary>
    private const int DefaultMaximumSpannedColumns = 1000;

    /// <summary>The default most pages one row is split over.</summary>
    private const int DefaultMaximumPagesPerRow = 10_000;

    /// <summary>
    /// Gets the last column a spanning cell may reach; the default is 1000. The table's layout is sized by its rows times its
    /// columns, so raise it only for tables whose size is known.
    /// </summary>
    public int MaximumSpannedColumns { get; init; } = DefaultMaximumSpannedColumns;

    /// <summary>
    /// Gets the most pages one row may be split over; the default is 10,000. A row taller than that is refused rather than
    /// adding pages until memory runs out.
    /// </summary>
    public int MaximumPagesPerRow { get; init; } = DefaultMaximumPagesPerRow;

    /// <summary>Gets the number of leading rows that are header rows: they are tagged <c>TH</c> and repeat on every page. The default is one.</summary>
    public int HeaderRows { get; init; } = 1;

    /// <summary>
    /// Gets the width of each column in points, from the first. A column with no entry, or an entry of zero or less, is sized to its
    /// text and shares what the explicit widths leave. When the columns are wider than the page's text they are scaled to fit.
    /// For mixed fixed, proportional and automatic column sizing, use <see cref="ColumnSizing"/>.
    /// </summary>
    public IReadOnlyList<float> ColumnWidths { get; init; } = [];

    /// <summary>
    /// Gets the sizing specification of each column (<see cref="PdfTableColumnWidth.Auto"/>,
    /// <see cref="PdfTableColumnWidth.Fixed(float)"/>, or <see cref="PdfTableColumnWidth.Proportional(float)"/>), from the
    /// first column. When an entry is present for a column index, it takes precedence over <see cref="ColumnWidths"/>.
    /// </summary>
    public IReadOnlyList<PdfTableColumnWidth> ColumnSizing { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the table expands to fill the full available content width
    /// (<c>PageWidth - 2 * Margin</c>) even when its cells contain short text. When <see langword="false"/> (the default),
    /// automatic columns shrink to fit their content unless proportional columns are used or the content exceeds the page width.
    /// </summary>
    public bool FillAvailableWidth { get; init; }

    /// <summary>Gets how the text of each column lines up, from the first; a column with no entry is left aligned.</summary>
    public IReadOnlyList<PdfTableAlignment> ColumnAlignments { get; init; } = [];

    /// <summary>Gets the space between a cell's edge and its text, on every side, in points.</summary>
    public float CellPadding { get; init; } = DefaultPadding;

    /// <summary>Gets the stroke of the cell borders, or <see langword="null"/> for a table with no borders.</summary>
    public PdfStroke? Border { get; init; } = PdfStroke.Black(DefaultBorderWidth);

    /// <summary>Gets which lines the border draws; the default is a full grid.</summary>
    public PdfTableBorderMode BorderMode { get; init; }

    /// <summary>Gets the default font for body cells, or <see langword="null"/> to use <see cref="PdfFlowOptions.BodyFont"/>.</summary>
    public PdfCanvasFont? BodyFont { get; init; }

    /// <summary>Gets the default font for header cells, or <see langword="null"/> to use <see cref="PdfFlowOptions.HeadingFont"/> (or the body font).</summary>
    public PdfCanvasFont? HeaderFont { get; init; }

    /// <summary>Gets the default font size in points for cells in this table, or <see langword="null"/> to use <see cref="PdfFlowOptions.BodySize"/>.</summary>
    public float? FontSize { get; init; }

    /// <summary>Gets the default text colour for cells in this table; the default is black.</summary>
    public PdfRgbColor TextColor { get; init; } = PdfRgbColor.Black;

    /// <summary>Gets the ordered fallback fonts for cells in this table, or <see langword="null"/> to inherit <see cref="PdfFlowOptions.FallbackFonts"/>.</summary>
    public IReadOnlyList<PdfCanvasFont>? FallbackFonts { get; init; }

    /// <summary>Builds a full-width table with one repeating header row and one body row per record.</summary>
    /// <typeparam name="T">The type of record in each body row.</typeparam>
    /// <param name="records">The records in display order, enumerated once.</param>
    /// <param name="columns">One or more columns in display order; each selector runs once per record.</param>
    /// <param name="cancellationToken">Cancels the conversion between rows.</param>
    /// <returns>A table that contains only the header if the sequence is empty.</returns>
    /// <exception cref="ArgumentNullException">The records sequence, a column or the result of a cell style callback is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are no columns, a width is invalid or a styled cell spans more or less than one row or column.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfFlowTable FromRecords<T>(IEnumerable<T> records, ReadOnlySpan<PdfTableColumn<T>> columns, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentOutOfRangeException.ThrowIfZero(columns.Length, nameof(columns));
        cancellationToken.ThrowIfCancellationRequested();

        var header = new PdfTableCell[columns.Length];
        var sizes = new PdfTableColumnWidth[columns.Length];
        var alignments = new PdfTableAlignment[columns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            var column = columns[i];
            ArgumentNullException.ThrowIfNull(column, nameof(columns));
            column.Width.Validate();
            header[i] = new(column.Header);
            sizes[i] = column.Width;
            alignments[i] = column.Alignment;
        }

        var rows = new List<PdfTableRow> { new(header) };
        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cells = new PdfTableCell[columns.Length];
            for (var i = 0; i < columns.Length; i++)
            {
                var column = columns[i];
                var cell = new PdfTableCell(column.TextSelector(record) ?? string.Empty);
                if (column.StyleCell is { } style)
                {
                    cell = style(record, cell);
                    ArgumentNullException.ThrowIfNull(cell);
                    ArgumentOutOfRangeException.ThrowIfNotEqual(cell.ColumnSpan, 1);
                    ArgumentOutOfRangeException.ThrowIfNotEqual(cell.RowSpan, 1);
                }

                cells[i] = cell;
            }

            rows.Add(new(cells));
            cancellationToken.ThrowIfCancellationRequested();
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(rows) { FillAvailableWidth = true, ColumnSizing = sizes, ColumnAlignments = alignments };
    }

    /// <summary>Returns a copy with backgrounds applied to header rows and every second body row.</summary>
    /// <param name="header">The header background, or null to leave header cells unchanged.</param>
    /// <param name="alternatingBody">The background for the second, fourth and subsequent even body rows, or null for no banding.</param>
    /// <param name="cancellationToken">Cancels the colouring between rows.</param>
    /// <returns>The styled table. Explicit cell backgrounds take precedence, and spanning cells use their starting row.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A colour component is not between zero and one.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PdfFlowTable WithRowShading(PdfRgbColor? header, PdfRgbColor? alternatingBody, CancellationToken cancellationToken) =>
        WithRowColors(header, alternatingBody, null, cancellationToken);

    /// <summary>Applies reusable table colours, padding and borders without overriding explicitly coloured cells.</summary>
    /// <param name="style">The appearance to apply to the table and its header and body cells.</param>
    /// <param name="cancellationToken">Cancels the styling between rows.</param>
    /// <returns>A styled copy of the table.</returns>
    /// <exception cref="ArgumentNullException">The style is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A colour is invalid or a dimension is negative or not finite.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public PdfFlowTable WithStyle(PdfFlowTableStyle style, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(style);
        style.BodyTextColor.Validate();
        ValidateDimension(style.CellPadding, nameof(style.CellPadding));
        if (style.Border is { } border)
        {
            new PdfRgbColor(border.Red, border.Green, border.Blue).Validate();
            ValidateDimension(border.Width, nameof(border.Width));
        }

        var table = WithRowColors(style.HeaderBackground, style.AlternatingBodyBackground, style.HeaderTextColor, cancellationToken);
        return table with { TextColor = style.BodyTextColor, CellPadding = style.CellPadding, Border = style.Border, BorderMode = style.BorderMode };
    }

    /// <summary>Applies row colours without replacing explicit cell colours.</summary>
    /// <param name="row">The row to shade.</param>
    /// <param name="background">The background colour.</param>
    /// <param name="text">The text colour.</param>
    /// <returns>The coloured row.</returns>
    private static PdfTableRow ColorRow(PdfTableRow row, PdfRgbColor? background, PdfRgbColor? text)
    {
        if (background is null && text is null)
        {
            return row;
        }

        var cells = new PdfTableCell[row.Cells.Count];
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = row.Cells[i];
            var fill = cell.BackgroundColor ?? background;
            var ink = cell.TextColor ?? text;
            cells[i] = fill == cell.BackgroundColor && ink == cell.TextColor
                ? cell
                : cell with { BackgroundColor = fill, TextColor = ink };
        }

        return row with { Cells = cells };
    }

    /// <summary>Rejects invalid dimensions before applying a style.</summary>
    /// <param name="value">The dimension in points.</param>
    /// <param name="name">The name used if the dimension is invalid.</param>
    private static void ValidateDimension(float value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, name);
        ArgumentOutOfRangeException.ThrowIfEqual(float.IsFinite(value), false, name);
    }

    /// <summary>Applies row colours to cells with no explicit colour.</summary>
    /// <param name="header">The header background.</param>
    /// <param name="alternatingBody">The background of alternating body rows.</param>
    /// <param name="headerText">The colour of header text.</param>
    /// <param name="cancellationToken">Cancels the colouring between rows.</param>
    /// <returns>A copy with the row colours applied.</returns>
    private PdfFlowTable WithRowColors(PdfRgbColor? header, PdfRgbColor? alternatingBody, PdfRgbColor? headerText, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        header?.Validate();
        alternatingBody?.Validate();
        headerText?.Validate();
        if (header is null && alternatingBody is null && headerText is null)
        {
            return this;
        }

        var headerRows = Math.Clamp(HeaderRows, 0, Rows.Count);
        var rows = new PdfTableRow[Rows.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = Rows[i];
            var bodyBackground = ((i - headerRows) & 1) == 1 ? alternatingBody : null;
            rows[i] = i < headerRows ? ColorRow(row, header, headerText) : ColorRow(row, bodyBackground, null);
        }

        return this with { Rows = rows };
    }
}
