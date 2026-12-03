// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Barcodes;
using HyperPdfLibrary.Charts;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks how blocks become the items that flow: rules, list items and notes that do not start with a paragraph, captions and contents lists.</summary>
public sealed class FlattenerTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 600F;

    /// <summary>The height of the test chart.</summary>
    private const float ChartHeight = 60F;

    /// <summary>The kind of the test captions.</summary>
    private const string Figure = "Figure";

    /// <summary>The kind of captions no block has.</summary>
    private const string Table = "Table";

    /// <summary>The text of the test heading.</summary>
    private const string HeadingText = "Heading";

    /// <summary>The names of the test chart's bars.</summary>
    private static readonly string[] ChartNames = ["a"];

    /// <summary>The amounts of the test chart's bars.</summary>
    private static readonly double[] ChartAmounts = [1.0];

    /// <summary>List items and endnotes that start with a rule, have none of their own, or have more after their paragraph are all laid out.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ItemsThatDoNotStartWithAParagraphAreLaidOut()
    {
        var rule = new PdfRule();
        var list = new PdfList(PdfListKind.Bullet, [new([rule, PdfParagraph.Of("after rule")]), new([]), new([PdfParagraph.Of("first"), PdfParagraph.Of("second")])]);
        var endnotes = PdfParagraph.Of(new PdfRun("text"), new PdfEndnote([rule, PdfParagraph.Of("ruled note")]), new PdfEndnote([PdfParagraph.Of("one"), PdfParagraph.Of("two")]));

        var report = await ComposeAsync(rule, list, endnotes, new PdfEndnoteList());

        await Assert.That(report.Diagnostics).IsEmpty();
    }

    /// <summary>Captions without a kind or content, and captions below content of several blocks, are laid out.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CaptionsOfEveryShapeAreLaidOut()
    {
        var plain = new PdfCaption(string.Empty, [new PdfRun("Plain")]);
        var below = new PdfCaption(Figure, [new PdfRun("Below")]) { Content = new PdfList(PdfListKind.Bullet, [PdfListItem.Of("a"), PdfListItem.Of("b")]), Position = PdfCaptionPosition.Below };

        var report = await ComposeAsync(plain, below);

        await Assert.That(report.Diagnostics).IsEmpty();
    }

    /// <summary>Contents lists pick their captions or headings, take their entry style, can leave out page numbers, and say when they list nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ContentsListsPickTheirEntries()
    {
        var figures = PdfTableOfContents.ForCaptions("Figures", Figure) with { ShowPageNumbers = false, EntryStyle = PdfStyleNames.Normal };
        var tables = PdfTableOfContents.ForCaptions("Tables", Table);
        var headings = PdfTableOfContents.ForHeadings("Contents", 1);
        var caption = PdfCaption.Figure(PdfParagraph.Of("[map]"), "Map");

        var report = await ComposeAsync(figures, tables, headings, PdfParagraph.Heading(1, HeadingText), caption);

        await Assert.That(report.Diagnostics.Count(static d => d.Issue == PdfComposeIssue.EmptyContents)).IsEqualTo(1);
    }

    /// <summary>Contents entries take the document's style for their level when it has one, and a barcode draws in its own colours.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EntriesAndBarcodesTakeTheirStyles()
    {
        var creator = CompositionKit.CreateCreator(false);
        var styles = CompositionKit.CreateStyles(creator);
        styles.Add(new("TOC 1") { BasedOn = PdfStyleNames.Normal, Character = new() { Color = PdfCanvasColor.Rgb(1F, 0F, 0F) } });
        var style = new PdfBarcodeStyle(PdfCanvasColor.Rgb(0F, 0F, 1F), null);
        var barcode = new PdfBarcodeBlock(PdfBarcode.CreateQr("code", PdfQrErrorCorrection.Low), ChartHeight, ChartHeight) { Style = style };
        PdfBlock[] blocks = [PdfTableOfContents.ForHeadings("Contents", 1), PdfParagraph.Heading(1, HeadingText), barcode];
        var section = new PdfSection(blocks) { Setup = CompositionKit.CreateSetup(PageHeight) };

        var layout = LayoutPasses.Run(new(styles, [section]), PdfComposeOptions.Default, false, CancellationToken.None).Layout;
        var commands = layout.Pages.SelectMany(static p => p.Commands).ToList();

        await Assert.That(commands.OfType<TextCommand>().Any(static t => t.Text == HeadingText && t.Color == PdfCanvasColor.Rgb(1F, 0F, 0F))).IsTrue();
        await Assert.That(commands.OfType<BarcodeCommand>().Single().Style).IsEqualTo(style);
    }

    /// <summary>A paragraph with an id in a header records no references, since headers are not part of the body.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeaderParagraphsRecordNoReferences()
    {
        var creator = CompositionKit.CreateCreator(false);
        var header = PdfRunningContent.Of(PdfParagraph.Of(new PdfRun("see "), new PdfCrossReference("body") { Display = PdfReferenceDisplay.Text }) with { Id = "head" });
        var section = new PdfSection([PdfParagraph.Of("Body") with { Id = "body" }]) { Setup = CompositionKit.CreateSetup(PageHeight), Header = header };

        var report = PdfComposer.Plan(creator, new(CompositionKit.CreateStyles(creator), [section]), null, CancellationToken.None);

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.ReferenceCycle)).IsFalse();
    }

    /// <summary>A chart without a style in a document whose Normal style has no typeface is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChartsNeedATypeface()
    {
        var creator = CompositionKit.CreateCreator(false);
        var chart = new PdfChart(PdfChartKind.Column, "Chart", ChartNames, new PdfChartSeries[] { new("S", ChartAmounts) });
        var styles = new PdfStyleSheet();
        styles.Add(new(PdfStyleNames.Normal));
        var section = new PdfSection([new PdfChartBlock(chart, ChartHeight)]) { Setup = CompositionKit.CreateSetup(PageHeight) };

        await Assert.That(() => PdfComposer.Plan(creator, new(styles, [section]), null, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Composes blocks into a tagged document.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The report.</returns>
    private static async Task<PdfComposeReport> ComposeAsync(params PdfBlock[] blocks)
    {
        var creator = CompositionKit.CreateCreator(true);
        var (_, report) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, blocks), null);
        return report;
    }
}
