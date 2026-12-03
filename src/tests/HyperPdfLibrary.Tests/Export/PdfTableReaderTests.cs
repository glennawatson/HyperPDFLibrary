// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Export;

/// <summary>Checks joining tables across pages into logical tables, and their delimited output.</summary>
public sealed class PdfTableReaderTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 220F;

    /// <summary>The number of data rows of the long table, enough for three pages.</summary>
    private const int LongRows = 18;

    /// <summary>The number of pages the long table covers.</summary>
    private const int LongPages = 3;

    /// <summary>The width of the ruling lines.</summary>
    private const float RuleWidth = 0.5F;

    /// <summary>The wider weight of the second table's first column.</summary>
    private const float WideWeight = 3F;

    /// <summary>The span of a merged cell.</summary>
    private const int BothColumns = 2;

    /// <summary>The amount in the raw text test.</summary>
    private const decimal Amount = 1234.50M;

    /// <summary>A three-page tagged table with a repeated header reads as one table whose cells keep their pages and bounds.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TaggedTableAcrossPagesIsJoined()
    {
        var result = await ReadAsync(true, LongTable(false));

        var table = result.Tables.Single();
        await Assert.That(table.FirstPage).IsEqualTo(0);
        await Assert.That(table.LastPage).IsEqualTo(LongPages - 1);
        await Assert.That(table.RowCount).IsEqualTo(LongRows + 1);
        await Assert.That(table.HeaderRowCount).IsEqualTo(1);
        await Assert.That(table.Cells.Count(static c => c.Text == "Item")).IsEqualTo(1);
        await Assert.That(table.Cells.Single(static c => c.Text == $"Row {LongRows - 1}").PageIndex).IsEqualTo(LongPages - 1);
        await Assert.That(table.Cells.All(static c => c.Bounds.Width > 0F)).IsTrue();
        await Assert.That(table.ToGrid()[LongRows][0]).IsEqualTo($"Row {LongRows - 1}");
    }

    /// <summary>An untagged ruled table across pages is joined from the inferred layout.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RuledTableAcrossPagesIsJoined()
    {
        var result = await ReadAsync(false, LongTable(true));

        var table = result.Tables.Single();
        await Assert.That(table.LastPage).IsGreaterThan(table.FirstPage);
        await Assert.That(table.ToGrid().Count(static r => r[0] == "Item")).IsEqualTo(1);
        await Assert.That(table.ToGrid()[^1][0]).IsEqualTo($"Row {LongRows - 1}");
    }

    /// <summary>A table on the next page whose columns do not line up is kept apart, with a note.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MisalignedTablesAreKeptApart()
    {
        var result = await ReadAsync(true, SmallTable(1F, "A"), PdfPageBreak.Instance, SmallTable(WideWeight, "B"));

        await Assert.That(result.Tables.Count).IsEqualTo(BothColumns);
        await Assert.That(result.Notes.Single().PageIndex).IsEqualTo(1);
    }

    /// <summary>Two tables on one page are never joined, even with the same columns.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TablesOnOnePageStayApart()
    {
        var result = await ReadAsync(true, SmallTable(1F, "A"), SmallTable(1F, "B"));

        await Assert.That(result.Tables.Count).IsEqualTo(BothColumns);
        await Assert.That(result.Notes.Count).IsEqualTo(0);
    }

    /// <summary>A merged cell's text is in its top left place, the places it covers are empty, and text is kept exactly as read.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DelimitedOutputKeepsSpansAndRawText()
    {
        var grid = new PdfGrid(
            [PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)],
            [
                Row("Name", "Amount"),
                Row("Say \"hi\"", "1,234.50"),
                new([new([PdfParagraph.Of("Both")]) { ColumnSpan = BothColumns }]),
            ]) { HeaderRows = 1 };

        var table = (await ReadAsync(true, grid)).Tables.Single();
        var amount = table.Cells.Single(static c => c.Text == "1,234.50");

        await Assert.That(table.ToCsv()).IsEqualTo("Name,Amount\r\n\"Say \"\"hi\"\"\",\"1,234.50\"\r\nBoth,\r\n");
        await Assert.That(table.ToTsv()).Contains("1,234.50\r\n");
        await Assert.That(amount.TryGetNumber(out var value)).IsTrue();
        await Assert.That(value).IsEqualTo(Amount);
        await Assert.That(table.Cells.Single(static c => c.Text == "Both").ColumnSpan).IsEqualTo(BothColumns);
    }

    /// <summary>A region limits which tables are read.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RegionLimitsTables()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true, SmallTable(1F, "A")), null);

        var result = PdfTableReader.Read(document, new() { Region = new(0F, 0F, 1F, 1F) }, CancellationToken.None);

        await Assert.That(result.Tables.Count).IsEqualTo(0);
    }

    /// <summary>A cancelled token stops reading.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CancellationStopsReading()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true, SmallTable(1F, "A")), null);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.That(() => PdfTableReader.Read(document, null, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Makes a row of paragraphs.</summary>
    /// <param name="texts">The cells' text.</param>
    /// <returns>The row.</returns>
    private static PdfGridRow Row(params string[] texts) => new([.. texts.Select(static t => new PdfGridCell([PdfParagraph.Of(t)]))]);

    /// <summary>Makes a table long enough for three pages, its header repeated on each.</summary>
    /// <param name="ruled">Whether it has ruling lines.</param>
    /// <returns>The table.</returns>
    private static PdfGrid LongTable(bool ruled)
    {
        var rows = new List<PdfGridRow> { Row("Item", "Value") };
        for (var i = 0; i < LongRows; i++)
        {
            rows.Add(Row($"Row {i}", $"{i}"));
        }

        var grid = new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], rows) { HeaderRows = 1 };
        return ruled ? grid with { Lines = PdfBorderSide.Solid(RuleWidth, PdfCanvasColor.Black) } : grid;
    }

    /// <summary>Makes a small two-column table.</summary>
    /// <param name="firstWeight">The weight of the first column.</param>
    /// <param name="name">Text that names the table.</param>
    /// <returns>The table.</returns>
    private static PdfGrid SmallTable(float firstWeight, string name) =>
        new([PdfGridColumn.Star(firstWeight), PdfGridColumn.Star(1F)], [Row("Key", "Value"), Row($"{name}1", "1"), Row($"{name}2", "2")]) { HeaderRows = 1 };

    /// <summary>Composes blocks and reads the tables.</summary>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The tables.</returns>
    private static async Task<PdfTableReadResult> ReadAsync(bool tagged, params PdfBlock[] blocks)
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(tagged, blocks), null);
        return PdfTableReader.Read(document, null, CancellationToken.None);
    }

    /// <summary>Composes blocks.</summary>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The file.</returns>
    private static async Task<byte[]> CreateAsync(bool tagged, params PdfBlock[] blocks)
    {
        var creator = CompositionKit.CreateCreator(tagged);
        var (pdf, _) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, blocks), null);
        return pdf;
    }
}
