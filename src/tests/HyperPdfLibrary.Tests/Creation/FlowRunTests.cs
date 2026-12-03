// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>How <see cref="FlowRun"/> keeps chains of blocks together and fits images into what is left of a page.</summary>
public sealed class FlowRunTests
{
    /// <summary>The width of the test pages.</summary>
    private const float PageWidth = 300F;

    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The page margin.</summary>
    private const float Margin = 30F;

    /// <summary>A short paragraph's word count.</summary>
    private const int ShortWords = 10;

    /// <summary>A paragraph longer than a page.</summary>
    private const int PageAndMoreWords = 400;

    /// <summary>The size of the smaller table text.</summary>
    private const float SmallTableText = 9F;

    /// <summary>The space set on a rule.</summary>
    private const float RuleSpace = 4F;

    /// <summary>The height of a fixed-height table row, which makes the table use rich layout.</summary>
    private const float FixedRowHeight = 20F;

    /// <summary>The width of the small image.</summary>
    private const float SmallImageWidth = 50F;

    /// <summary>The width of the wide images.</summary>
    private const float WideImageWidth = 240F;

    /// <summary>The pixels down a tall image for each pixel across.</summary>
    private const int TallImageRatio = 4;

    /// <summary>The pixels across the near page-high image.</summary>
    private const int NearPageImageWidth = 48;

    /// <summary>The pixels down the near page-high image: 240 points wide makes it 335 points high.</summary>
    private const int NearPageImageHeight = 67;

    /// <summary>The bytes in one RGB pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>Two pages.</summary>
    private const int TwoPages = 2;

    /// <summary>The text of the headings.</summary>
    private const string HeadingText = "Heading";

    /// <summary>The text of the block after a chain.</summary>
    private const string Tail = "Tail";

    /// <summary>A chain whose last block also keeps with the next stays on the page it fits on.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChainEndingOnAKeptBlockStaysTogether()
    {
        var (pages, pdf) = Layout(static _ => [Paragraph(ShortWords), new PdfFlowHeading(1, HeadingText), new PdfFlowParagraph(Tail) { KeepWithNext = true }]);

        await Assert.That(pages).IsEqualTo(1);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains(Tail);
    }

    /// <summary>A page break ends a chain: the blocks before it are kept, and the block after it starts a new page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PageBreakEndsAChain()
    {
        var (pages, pdf) = Layout(static _ =>
        [
            Paragraph(ShortWords),
            new PdfFlowHeading(1, HeadingText),
            new PdfFlowParagraph("Kept") { KeepWithNext = true },
            new PdfFlowPageBreak(),
            new PdfFlowParagraph(Tail),
        ]);

        await Assert.That(pages).IsEqualTo(TwoPages);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains("Kept");
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 1)).Contains(Tail);
    }

    /// <summary>A page break that keeps with the next block still breaks the page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task KeptPageBreakStillBreaks()
    {
        var (pages, pdf) = Layout(static _ => [Paragraph(ShortWords), new PdfFlowPageBreak { KeepWithNext = true }, new PdfFlowParagraph(Tail)]);

        await Assert.That(pages).IsEqualTo(TwoPages);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 1)).Contains(Tail);
    }

    /// <summary>A kept block taller than a page does not move the heading before it, since the chain could never fit.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChainTallerThanAPageStays()
    {
        var (pages, pdf) = Layout(static _ =>
        [
            Paragraph(ShortWords),
            new PdfFlowHeading(1, HeadingText),
            Paragraph(PageAndMoreWords) with { KeepWithNext = true },
            new PdfFlowParagraph(Tail),
        ]);

        await Assert.That(pages).IsGreaterThan(1);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains(HeadingText);
    }

    /// <summary>Rules, code and tables with their own spacing are measured into a chain, which fits on the first page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RulesCodeAndTablesJoinAChain()
    {
        var (pages, pdf) = Layout(static _ =>
        [
            Paragraph(ShortWords),
            new PdfFlowRule { SpaceBefore = RuleSpace, KeepWithNext = true },
            new PdfFlowRule { SpaceAfter = RuleSpace, KeepWithNext = true },
            new PdfFlowCodeBlock("var x = 1;") { KeepWithNext = true },
            new PdfFlowTable([PdfTableRow.FromText("Small", "Text")]) { FontSize = SmallTableText, KeepWithNext = true },
            new PdfFlowTable([PdfTableRow.FromText("Body", "Text")]) { KeepWithNext = true },
            new PdfFlowParagraph(Tail),
        ]);

        await Assert.That(pages).IsEqualTo(1);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains(Tail);
    }

    /// <summary>A rich table measured for a chain is reused when it is written, and a different table builds its own grid.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RichTablesInAChainAreMeasuredAndWritten()
    {
        var (pages, pdf) = Layout(static _ =>
        [
            Paragraph(ShortWords),
            new PdfFlowHeading(1, HeadingText),
            RichTable("First") with { KeepWithNext = true },
            RichTable("Second"),
        ]);
        var text = await CreatedFiles.TextOfAsync(pdf, 0);

        await Assert.That(pages).IsEqualTo(1);
        await Assert.That(text).Contains("First");
        await Assert.That(text).Contains("Second");
    }

    /// <summary>An image that fits after a paragraph stays on its page, and a clipped image is measured at its full width.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ImagesFitAfterOtherBlocks()
    {
        var (pages, _) = Layout(static creator =>
        [
            Paragraph(ShortWords),
            new PdfFlowImage(Image(creator, 1), "Small", SmallImageWidth) { Fit = PdfFlowImageFit.ScaleToWidth },
            new PdfFlowHeading(1, HeadingText),
            new PdfFlowImage(Image(creator, 1), "Clipped", SmallImageWidth) { Fit = PdfFlowImageFit.ClipOverflow },
            new PdfFlowHeading(1, HeadingText),
            new PdfFlowImage(Image(creator, 1), "Pixel sized"),
        ]);

        await Assert.That(pages).IsEqualTo(1);
    }

    /// <summary>
    /// A tall image moves to a new page. Kept with a heading, the heading moves with it and the image is clipped to the rest
    /// of that page below the heading.
    /// </summary>
    /// <param name="withHeading">Whether a heading comes before the image.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TallImageMovesToANewPage(bool withHeading)
    {
        var (pages, pdf) = Layout(creator =>
        {
            var image = new PdfFlowImage(Image(creator, TallImageRatio), "Tall", WideImageWidth) { Fit = PdfFlowImageFit.ScaleToWidth };
            return withHeading ? [Paragraph(ShortWords), new PdfFlowHeading(1, HeadingText), image] : [Paragraph(ShortWords), image];
        });

        await Assert.That(pages).IsEqualTo(TwoPages);
        await Assert.That((await CreatedFiles.TextOfAsync(pdf, 1)).Contains(HeadingText, StringComparison.Ordinal)).IsEqualTo(withHeading);
    }

    /// <summary>An image that scales to what is left starts the first page, uses a page that is open but empty, and moves on from a full page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ImageScaledToTheRemainingSpaceFindsRoom()
    {
        var (first, _) = Layout(static creator => [Remaining(creator)]);
        var (afterBookmark, _) = Layout(static creator => [new PdfFlowBookmark(1, "Figure") { KeepWithNext = false }, Remaining(creator)]);
        var (afterFullPage, _) = Layout(static creator =>
        [
            new PdfFlowImage(Image(creator, NearPageImageWidth, NearPageImageHeight), "Near page", WideImageWidth),
            Remaining(creator),
        ]);

        await Assert.That(first).IsEqualTo(1);
        await Assert.That(afterBookmark).IsEqualTo(1);
        await Assert.That(afterFullPage).IsEqualTo(TwoPages);
    }

    /// <summary>Lays out blocks on small test pages.</summary>
    /// <param name="blocks">Makes the blocks for the document.</param>
    /// <returns>The number of pages and the document.</returns>
    private static (int Pages, byte[] Pdf) Layout(Func<PdfDocumentCreator, PdfFlowBlock[]> blocks)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var options = new PdfFlowOptions(creator.EmbedFont(CreationTestKit.OpenFont())) { PageWidth = PageWidth, PageHeight = PageHeight, Margin = Margin };
        var pages = PdfTextFlow.Add(creator, blocks(creator), options, CancellationToken.None);
        return (pages, creator.ToArray());
    }

    /// <summary>Makes a paragraph of numbered words.</summary>
    /// <param name="count">The number of words.</param>
    /// <returns>The paragraph.</returns>
    private static PdfFlowParagraph Paragraph(int count) => new(string.Join(' ', Enumerable.Range(0, count).Select(static i => $"word{i:D3}")));

    /// <summary>Makes a table with a fixed-height row, which uses rich layout.</summary>
    /// <param name="text">The cell text.</param>
    /// <returns>The table.</returns>
    private static PdfFlowTable RichTable(string text) => new([PdfTableRow.FromText(text) with { Height = FixedRowHeight }]) { HeaderRows = 0 };

    /// <summary>Makes an image that scales to the space left on the page.</summary>
    /// <param name="creator">The document.</param>
    /// <returns>The image block.</returns>
    private static PdfFlowImage Remaining(PdfDocumentCreator creator) => new(Image(creator, 1), "Remaining", WideImageWidth) { Fit = PdfFlowImageFit.ScaleToRemaining };

    /// <summary>Adds a black image one pixel wide.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="height">The pixels down.</param>
    /// <returns>The image.</returns>
    private static PdfCreatedImage Image(PdfDocumentCreator creator, int height) => Image(creator, 1, height);

    /// <summary>Adds a black image.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="width">The pixels across.</param>
    /// <param name="height">The pixels down.</param>
    /// <returns>The image.</returns>
    private static PdfCreatedImage Image(PdfDocumentCreator creator, int width, int height) =>
        creator.AddRaster(new(PdfRasterFormat.Rgb24, width, height, new byte[width * height * PixelBytes]), PdfImageOptions.Default, CancellationToken.None);
}
