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

    /// <summary>The header of the tables' second column.</summary>
    private const string ValueHeader = "Value";

    /// <summary>The span of a merged cell.</summary>
    private const int BothColumns = 2;

    /// <summary>The amount in the raw text test.</summary>
    private const decimal Amount = 1234.50M;

    /// <summary>The amount as written.</summary>
    private const string AmountText = "1,234.50";

    /// <summary>The width of the page as shown in the drawn-grid tests.</summary>
    private const int ShownWidth = 400;

    /// <summary>The height of the page as shown in the drawn-grid tests.</summary>
    private const int ShownHeight = 300;

    /// <summary>The baseline of the drawn grid's first row, from the top of the page as shown.</summary>
    private const int FirstBaseline = 60;

    /// <summary>The distance between the drawn grid's rows.</summary>
    private const int RowStep = 20;

    /// <summary>The left edges of the drawn grid's columns on the page as shown.</summary>
    private static readonly int[] ColumnLefts = [40, 160, 280];

    /// <summary>The drawn grid's cells, header first.</summary>
    private static readonly string[][] DrawnGrid =
    [
        ["Item", "Qty", "Price"],
        ["Bolts", "12", AmountText],
        ["Nuts", "40", "18.25"],
        ["Washers", "100", "7.00"],
        ["Screws", "65", "22.10"],
    ];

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

    /// <summary>A tagged table with no header rows across pages is joined, and its first row is not taken for a repeated header.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TableWithoutHeadersAcrossPagesIsJoined()
    {
        var result = await ReadAsync(true, LongTable(false) with { HeaderRows = 0 });

        var table = result.Tables.Single();
        await Assert.That(table.LastPage).IsGreaterThan(table.FirstPage);
        await Assert.That(table.HeaderRowCount).IsEqualTo(0);
        await Assert.That(table.RowCount).IsEqualTo(LongRows + 1);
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
                Row("Say \"hi\"", AmountText),
                new([new([PdfParagraph.Of("Both")]) { ColumnSpan = BothColumns }]),
            ]) { HeaderRows = 1 };

        var table = (await ReadAsync(true, grid)).Tables.Single();
        var amount = table.Cells.Single(static c => c.Text == AmountText);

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

    /// <summary>A region beside, above or below a table leaves it out, and a region over it keeps it.</summary>
    /// <param name="left">The region's left.</param>
    /// <param name="top">The region's top.</param>
    /// <param name="right">The region's right.</param>
    /// <param name="bottom">The region's bottom.</param>
    /// <param name="found">Whether the table is read.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(0F, 0F, 10F, 220F, false)]
    [Arguments(290F, 0F, 300F, 220F, false)]
    [Arguments(0F, 0F, 300F, 10F, false)]
    [Arguments(0F, 210F, 300F, 220F, false)]
    [Arguments(0F, 0F, 300F, 220F, true)]
    public async Task RegionsBesideTheTableLeaveItOut(float left, float top, float right, float bottom, bool found)
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true, SmallTable(1F, "A")), null);

        var result = PdfTableReader.Read(document, new() { Region = new(left, top, right, bottom) }, CancellationToken.None);

        await Assert.That(result.Tables.Count == 1).IsEqualTo(found);
    }

    /// <summary>A quote or line end cannot separate fields.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task QuoteSeparatorsAreRefused()
    {
        var table = (await ReadAsync(true, SmallTable(1F, "A"))).Tables.Single();

        await Assert.That(() => table.ToDelimited('"')).Throws<ArgumentException>();
    }

    /// <summary>A table with the same columns after other content on the next page is kept apart, with a note saying why.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TableAfterOtherContentIsKeptApart()
    {
        var result = await ReadAsync(true, SmallTable(1F, "A"), PdfPageBreak.Instance, PdfParagraph.Of("Between"), SmallTable(1F, "B"));

        await Assert.That(result.Tables.Count).IsEqualTo(BothColumns);
        await Assert.That(result.Notes.Single().Message).Contains("other content comes between");
    }

    /// <summary>A table followed by other content on its page is not joined to a table on the next page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TableBeforeOtherContentIsKeptApart()
    {
        var result = await ReadAsync(true, SmallTable(1F, "A"), PdfParagraph.Of("After"), PdfPageBreak.Instance, SmallTable(1F, "B"));

        await Assert.That(result.Tables.Count).IsEqualTo(BothColumns);
        await Assert.That(result.Notes.Single().Message).Contains("other content comes between");
    }

    /// <summary>Tables with different numbers of columns on facing pages are kept apart without a note.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TablesOfOtherWidthsAreKeptApart()
    {
        var wide = new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], [Row("Key", ValueHeader, "Note"), Row("C1", "1", "x")]) { HeaderRows = 1 };

        var result = await ReadAsync(true, SmallTable(1F, "A"), PdfPageBreak.Instance, wide);

        await Assert.That(result.Tables.Count).IsEqualTo(BothColumns);
        await Assert.That(result.Notes.Count).IsEqualTo(0);
    }

    /// <summary>A table drawn with aligned columns and no rules is read as one table, with its numbers kept as written.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BorderlessTableIsRead()
    {
        using var document = PdfDocumentReader.Open(DrawnGridPage(false), null);

        var table = PdfTableReader.Read(document, null, CancellationToken.None).Tables.Single();

        await Assert.That(table.ToGrid()).IsEquivalentTo(DrawnGrid);
        await Assert.That(table.Cells.Single(static c => c.Text == AmountText).TryGetNumber(out var number)).IsTrue();
        await Assert.That(number).IsEqualTo(Amount);
    }

    /// <summary>The same table on a page turned a quarter, drawn to read upright when shown, gives the same grid.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TableOnATurnedPageIsReadAsShown()
    {
        using var document = PdfDocumentReader.Open(DrawnGridPage(true), null);

        var table = PdfTableReader.Read(document, null, CancellationToken.None).Tables.Single();

        await Assert.That(table.ToGrid()).IsEquivalentTo(DrawnGrid);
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

    /// <summary>Draws the grid as unruled text on an untagged page.</summary>
    /// <param name="turned">
    /// Whether the page is turned a quarter clockwise. The text is then drawn turned the other way, so the page as shown looks
    /// the same as the upright one: a point's distance from the top as shown is its distance from the left before turning,
    /// and its distance across is its distance up.
    /// </param>
    /// <returns>The file.</returns>
    private static byte[] DrawnGridPage(bool turned)
    {
        var content = new System.Text.StringBuilder();
        for (var r = 0; r < DrawnGrid.Length; r++)
        {
            var baseline = FirstBaseline + (r * RowStep);
            for (var c = 0; c < ColumnLefts.Length; c++)
            {
                var place = turned ? $"0 1 -1 0 {baseline} {ColumnLefts[c]}" : $"1 0 0 1 {ColumnLefts[c]} {ShownHeight - baseline}";
                _ = content.Append(System.Globalization.CultureInfo.InvariantCulture, $"BT /F1 10 Tf {place} Tm ({DrawnGrid[r][c]}) Tj ET\n");
            }
        }

        var pdf = turned
            ? new Rendering.RenderTestPdf(ShownHeight, ShownWidth) { PageEntries = "/Rotate 90" }
            : new Rendering.RenderTestPdf(ShownWidth, ShownHeight);
        pdf.Content = content.ToString();
        var font = pdf.AddObject("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        pdf.Resources = $"/Font << /F1 {font} 0 R >>";
        return pdf.ToBytes();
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
        var rows = new List<PdfGridRow> { Row("Item", ValueHeader) };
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
        new([PdfGridColumn.Star(firstWeight), PdfGridColumn.Star(1F)], [Row("Key", ValueHeader), Row($"{name}1", "1"), Row($"{name}2", "2")]) { HeaderRows = 1 };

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
