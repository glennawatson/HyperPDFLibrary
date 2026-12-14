// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks rebuilding compositions from documents and composing them again.</summary>
public sealed class PdfCompositionReaderTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The height of the short pages that make content run over page ends.</summary>
    private const float ShortPage = 200F;

    /// <summary>The catalog of the hand-written documents.</summary>
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>The number of columns of the test tables.</summary>
    private const int TwoColumns = 2;

    /// <summary>The number of data rows of the long table.</summary>
    private const int LongRows = 14;

    /// <summary>The number of words of the long paragraph.</summary>
    private const int LongWords = 90;

    /// <summary>The number of paragraphs in the two-column test.</summary>
    private const int ColumnParagraphs = 6;

    /// <summary>A tagged report is rebuilt, changed and composed again with the same text, list and table structure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TaggedReportRoundTrips()
    {
        var pdf = await ComposeAsync(true, PageHeight, Report());
        using var document = PdfDocumentReader.Open(pdf, null);
        var creator = CompositionKit.CreateCreator(true);

        var result = PdfCompositionReader.Read(document, CompositionKit.CreateStyles(creator), null, CancellationToken.None);
        var blocks = result.Composition.Sections[0].Blocks.ToList();
        blocks[0] = new PdfParagraph([new PdfRun("Revised report")]) { Style = PdfStyleNames.GetHeading(1) };
        var composition = result.Composition with { Sections = [result.Composition.Sections[0] with { Blocks = blocks }] };
        var (again, _) = await CompositionKit.WriteAsync(creator, composition, null);
        using var reread = PdfDocumentReader.Open(again, null);
        var markdown = PdfSemanticExport.ToMarkdown(PdfReadingStructure.Read(reread, 0), null);

        await Assert.That(blocks[1]).IsTypeOf<PdfParagraph>();
        await Assert.That(blocks.OfType<PdfList>().Single().Items.Count).IsEqualTo(TwoColumns);
        await Assert.That(blocks.OfType<PdfGrid>().Single().HeaderRows).IsEqualTo(1);
        await Assert.That(markdown).Contains("# Revised report");
        await Assert.That(markdown).Contains("[the site](<https://example.com/>)");
        await Assert.That(markdown).Contains("- First point");
        await Assert.That(markdown).Contains("| Name | Value |");
        await Assert.That(result.Notes.Count).IsEqualTo(0);
    }

    /// <summary>A table and a paragraph that run over page ends are each rebuilt whole, the repeated header once.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ContentOverPageEndsIsRebuiltWhole()
    {
        var rows = new List<PdfGridRow> { Row("Item", "Value") };
        rows.AddRange(Enumerable.Range(0, LongRows).Select(static i => Row($"Row {i}", $"{i}")));
        var table = new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], rows) { HeaderRows = 1 };
        var words = string.Join(' ', Enumerable.Range(0, LongWords).Select(static i => $"word{i:D2}"));

        var blocks = await RebuildAsync(true, ShortPage, table, PdfParagraph.Of(words));

        var grid = blocks.OfType<PdfGrid>().Single();
        await Assert.That(grid.Rows.Count).IsEqualTo(LongRows + 1);
        var paragraph = blocks.OfType<PdfParagraph>().Single();
        var text = string.Concat(paragraph.Inlines.OfType<PdfRun>().Select(static r => r.Text));
        await Assert.That(text).StartsWith("word00");
        await Assert.That(text).EndsWith($"word{LongWords - 1:D2}");
    }

    /// <summary>The rebuilt section takes the setup the options give, else its first page's size, else the default setup when there are no pages.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SetupComesFromTheOptionsOrThePages()
    {
        var styles = CompositionKit.CreateStyles(CompositionKit.CreateCreator(false));
        var given = CompositionKit.CreateSetup(ShortPage);
        using var composed = PdfDocumentReader.Open(await ComposeAsync(false, PageHeight, PdfParagraph.Of("text")), null);
        using var empty = PdfDocumentReader.Open(MiniPdf.Build(Catalog, "<< /Type /Pages /Kids [] /Count 0 >>"), null);

        var fromOptions = PdfCompositionReader.Read(composed, styles, new() { Setup = given }, CancellationToken.None);
        var fromPage = PdfCompositionReader.Read(composed, styles, null, CancellationToken.None);
        var fromNoPages = PdfCompositionReader.Read(empty, styles, null, CancellationToken.None);

        await Assert.That(fromOptions.Composition.Sections[0].Setup).IsEqualTo(given);
        await Assert.That(fromPage.Composition.Sections[0].Setup.Size.Height).IsEqualTo(PageHeight);
        await Assert.That(fromNoPages.Composition.Sections[0].Setup).IsEqualTo(new());
    }

    /// <summary>Untagged two-column text is rebuilt in reading order, one column after the other.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UntaggedColumnsKeepReadingOrder()
    {
        var creator = CompositionKit.CreateCreator(false);
        var paragraphs = Enumerable.Range(0, ColumnParagraphs).Select(static i => (PdfBlock)PdfParagraph.Of($"Paragraph {i} has a few words.")).ToArray();
        var section = new PdfSection(paragraphs) { Setup = CompositionKit.CreateSetup(PageHeight), Columns = new(TwoColumns) { Balance = true } };
        var (pdf, _) = await CompositionKit.WriteAsync(creator, new(CompositionKit.CreateStyles(creator), [section]), null);
        using var document = PdfDocumentReader.Open(pdf, null);

        var result = PdfCompositionReader.Read(document, CompositionKit.CreateStyles(CompositionKit.CreateCreator(false)), null, CancellationToken.None);
        var texts = result.Composition.Sections[0].Blocks.OfType<PdfParagraph>().Select(static p => string.Concat(p.Inlines.OfType<PdfRun>().Select(static r => r.Text))).ToList();
        var all = string.Join(" ", texts);
        var first = all.IndexOf("Paragraph 0", StringComparison.Ordinal);
        var last = all.IndexOf($"Paragraph {ColumnParagraphs - 1}", StringComparison.Ordinal);

        await Assert.That(first).IsGreaterThanOrEqualTo(0);
        await Assert.That(first).IsLessThan(last);
    }

    /// <summary>Figures are reported unless the host gives a stand-in block.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FiguresAreReportedOrReplaced()
    {
        const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" width="80" height="40"><title>A chart</title><rect width="80" height="40" fill="red"/></svg>""";
        var pdf = await ComposeAsync(true, PageHeight, PdfSvgImage.Parse(Svg).ToBlock());
        using var document = PdfDocumentReader.Open(pdf, null);
        var styles = CompositionKit.CreateStyles(CompositionKit.CreateCreator(true));

        var reported = PdfCompositionReader.Read(document, styles, null, CancellationToken.None);
        var replaced = PdfCompositionReader.Read(document, styles, new() { FigureFallback = static f => PdfParagraph.Of($"[{f.AlternateText}]") }, CancellationToken.None);

        var note = reported.Notes.Single();
        await Assert.That(note.Role).IsEqualTo(PdfSemanticRole.Figure);
        await Assert.That(note.Message).Contains("A chart");
        await Assert.That(replaced.Notes.Count).IsEqualTo(0);
        await Assert.That(replaced.Composition.Sections[0].Blocks.Count).IsEqualTo(1);
    }

    /// <summary>A cancelled token stops reading.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CancellationStopsReading()
    {
        using var document = PdfDocumentReader.Open(await ComposeAsync(true, PageHeight, Report()), null);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var styles = CompositionKit.CreateStyles(CompositionKit.CreateCreator(true));

        await Assert.That(() => PdfCompositionReader.Read(document, styles, null, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Makes the blocks of a small report.</summary>
    /// <returns>The blocks.</returns>
    private static PdfBlock[] Report() =>
    [
        new PdfParagraph([new PdfRun("Quarterly report")]) { Style = PdfStyleNames.GetHeading(1) },
        new PdfParagraph([new PdfRun("See "), PdfHyperlink.To(PdfLinkTarget.ToUri("https://example.com/"), "the site"), new PdfRun(" for more.")]),
        PdfList.Bulleted("First point", "Second point"),
        new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], [Row("Name", "Value"), Row("a", "1")]) { HeaderRows = 1 },
    ];

    /// <summary>Makes a row of paragraphs.</summary>
    /// <param name="texts">The cells' text.</param>
    /// <returns>The row.</returns>
    private static PdfGridRow Row(params string[] texts) => new([.. texts.Select(static t => new PdfGridCell([PdfParagraph.Of(t)]))]);

    /// <summary>Composes blocks and rebuilds them.</summary>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <param name="height">The page height.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The rebuilt blocks.</returns>
    private static async Task<IReadOnlyList<PdfBlock>> RebuildAsync(bool tagged, float height, params PdfBlock[] blocks)
    {
        using var document = PdfDocumentReader.Open(await ComposeAsync(tagged, height, blocks), null);
        var styles = CompositionKit.CreateStyles(CompositionKit.CreateCreator(tagged));
        return PdfCompositionReader.Read(document, styles, null, CancellationToken.None).Composition.Sections[0].Blocks;
    }

    /// <summary>Composes blocks.</summary>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <param name="height">The page height.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The file.</returns>
    private static async Task<byte[]> ComposeAsync(bool tagged, float height, params PdfBlock[] blocks)
    {
        var creator = CompositionKit.CreateCreator(tagged);
        var (pdf, _) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, height, blocks), null);
        return pdf;
    }
}
