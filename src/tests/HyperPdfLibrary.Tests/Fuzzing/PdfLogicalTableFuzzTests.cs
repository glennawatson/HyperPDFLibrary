// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the delimited representation of merged cells and special characters.</summary>
public sealed class PdfLogicalTableFuzzTests
{
    /// <summary>A merged cell covers both columns.</summary>
    private const int Columns = 2;

    /// <summary>Quoting and quote doubling apply to the field value, not to the empty part of its span.</summary>
    [Test]
    public void MergedCellsAndQuotesKeepTheirColumns() =>
        Gen.Select(Gen.Char['a', 'z'], Gen.OneOf(',', '\t', '|'), Gen.Byte, Gen.Enum<PdfNodeOrigin>()).Sample(static (letter, separator, page, origin) =>
        {
            var value = $"{letter}\"{separator}{letter}\n";
            var cell = new PdfLogicalTableCell(value, 0, 0, 1, Columns, true, page, default);
            var table = new PdfLogicalTable(origin, Columns, 1, [cell]);
            var escaped = $"\"{letter}\"\"{separator}{letter}\n\"";
            return table.ToDelimited(separator) == $"{escaped}{separator}\r\n" && table.ToCsv() == $"{escaped},\r\n" && table.ToTsv() == $"{escaped}\t\r\n"
                && table.ToGrid().Single().SequenceEqual([value, string.Empty]) && table.FirstPage == page && table.LastPage == page
                && table.ColumnCount == Columns && table.RowCount == 1 && table.HeaderRowCount == 1 && table.Origin == origin && table.Cells.Single() == cell;
        });

    /// <summary>A quote or line end cannot be a separator, even for an empty table.</summary>
    [Test]
    public void RejectsAmbiguousSeparators() =>
        Gen.OneOf('"', '\r', '\n').Sample(static separator =>
        {
            var table = new PdfLogicalTable(PdfNodeOrigin.Tagged, 0, 0, []);
            try
            {
                _ = table.ToDelimited(separator);
                return false;
            }
            catch (ArgumentException exception)
            {
                return exception.ParamName == "separator";
            }
        });
}
