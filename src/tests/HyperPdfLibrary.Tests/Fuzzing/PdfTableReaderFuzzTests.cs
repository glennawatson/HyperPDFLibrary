// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks source cells against logical tables and each delimited representation.</summary>
public sealed class PdfTableReaderFuzzTests
{
    /// <summary>The table has two columns and two rows.</summary>
    private const int Size = 2;

    /// <summary>The value drawn with a thousands separator.</summary>
    private const decimal Amount = 1234.50M;

    /// <summary>How many tables to read.</summary>
    private const int Samples = 8;

    /// <summary>Moving the region beyond any of a page's four edges excludes all its tables, with or without tags.</summary>
    [Test]
    public void RegionUsesBothAxes() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (tagged, useTags, margin) =>
            {
                using var document = SemanticExportDocument.Create(tagged, "Region", CancellationToken.None);
                var options = new PdfTableReadOptions { UseTags = useTags };
                var expected = PdfTableReader.Read(document, options, CancellationToken.None).Tables.Count;
                const int outside = 1000;
                var edge = outside + margin;
                PdfViewerRect[] excluded =
                [
                    new(-edge, -edge, -1, edge),
                    new(edge, -edge, edge + 1, edge),
                    new(-edge, -edge, edge, -1),
                    new(-edge, edge, edge, edge + 1),
                ];
                var included = options with { Region = new(-edge, -edge, edge, edge) };
                return PdfTableReader.Read(document, included, CancellationToken.None).Tables.Count == expected
                    && Array.TrueForAll(excluded, region => PdfTableReader.Read(document, options with { Region = region }, CancellationToken.None).Tables.Count == 0);
            },
            iter: Samples);

    /// <summary>Delimited output quotes only when needed, and reading a number never changes its printed form.</summary>
    [Test]
    public void TablesKeepNumbersAndQuotes() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (number, defaults) =>
            {
                var label = $"Item{number:X2}";
                using var document = SemanticExportDocument.Create(true, label, CancellationToken.None);
                var result = PdfTableReader.Read(document, defaults ? null : PdfTableReadOptions.Default, CancellationToken.None);
                var table = result.Tables.Single();
                var cell = table.Cells.Single(static cell => cell.Text == "1,234.50");
                var grid = table.ToGrid();
                return table.ColumnCount == Size && table.RowCount == Size && table.HeaderRowCount == 1
                    && cell.TryGetNumber(out var value) && value == Amount && !table.Cells[0].TryGetNumber(out _)
                    && grid[1][0] == label && grid[1][1] == cell.Text && cell.PageIndex == table.FirstPage && table.FirstPage == table.LastPage
                    && table.ToCsv().Contains($"{label},\"1,234.50\"", StringComparison.Ordinal)
                    && table.ToTsv().Contains($"{label}\t1,234.50", StringComparison.Ordinal)
                    && table.ToDelimited(';').Contains($"{label};1,234.50", StringComparison.Ordinal) && result.Notes.Count == 0;
            },
            iter: Samples);
}
