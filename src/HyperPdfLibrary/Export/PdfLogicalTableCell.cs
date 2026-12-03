// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>A cell of a logical table, with the text as drawn and where it came from.</summary>
/// <param name="Text">The cell's text, exactly as read; numbers are not reformatted.</param>
/// <param name="Row">The row in the logical table, counted from 0.</param>
/// <param name="Column">The column, counted from 0.</param>
/// <param name="RowSpan">How many rows the cell covers.</param>
/// <param name="ColumnSpan">How many columns the cell covers.</param>
/// <param name="IsHeader">Whether it is a header cell.</param>
/// <param name="PageIndex">The zero based page the cell is on.</param>
/// <param name="Bounds">Where the cell is on its page, in points from the top left.</param>
[DebuggerDisplay("PdfLogicalTableCell: [{Row},{Column}] {Text}")]
public sealed record PdfLogicalTableCell(string Text, int Row, int Column, int RowSpan, int ColumnSpan, bool IsHeader, int PageIndex, PdfViewerRect Bounds)
{
    /// <summary>
    /// Reads the text as a number in the invariant culture, allowing a sign, a decimal point, thousands commas and spacing
    /// around the number. The text itself is not changed.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns><see langword="true"/> when the text is a number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetNumber(out decimal value) =>
        decimal.TryParse(Text.AsSpan().Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
}
