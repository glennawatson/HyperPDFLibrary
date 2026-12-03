// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Headers, footers and page fields repeated by <see cref="PdfFlowOptions.PageTemplate"/>.</summary>
public sealed partial class FlowPageTemplateTests
{
    /// <summary>The width of the test pages.</summary>
    private const float PageWidth = 300F;

    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The page margin.</summary>
    private const float Margin = 30F;

    /// <summary>The height of the bands in the layout and branding tests.</summary>
    private const float BandHeight = 30F;

    /// <summary>The gap between a band and the body in the branding test.</summary>
    private const float BandSpacing = 10F;

    /// <summary>The number of words that fits on one test page.</summary>
    private const int OnePageWords = 5;

    /// <summary>The number of words that fills a few test pages.</summary>
    private const int SomePagesWords = 400;

    /// <summary>The number of words that fills at least three test pages.</summary>
    private const int ManyPagesWords = 900;

    /// <summary>The smallest page count the odd and even test needs.</summary>
    private const int ThreePages = 3;

    /// <summary>The index of the second page.</summary>
    private const int SecondPage = 1;

    /// <summary>The index of the third page.</summary>
    private const int ThirdPage = 2;

    /// <summary>The level below which a pixel channel counts as ink.</summary>
    private const byte Dark = 128;

    /// <summary>The level above which a channel counts as full.</summary>
    private const byte Full = 200;

    /// <summary>The level below which a channel counts as empty.</summary>
    private const byte Empty = 60;

    /// <summary>The x of a pixel inside the logo, a little in from the left margin.</summary>
    private const int LogoInset = 5;

    /// <summary>The pixels across the logo image.</summary>
    private const int LogoPixels = 2;

    /// <summary>One half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>The width of the rule under the header and over the footer.</summary>
    private const float RuleWidth = 2F;

    /// <summary>The header text of odd pages.</summary>
    private const string OddHeader = "Odd header";

    /// <summary>The header text of even pages.</summary>
    private const string EvenHeader = "Even header";

    /// <summary>The header text of the cover page.</summary>
    private const string CoverHeader = "Cover";

    /// <summary>The header title of the branded report.</summary>
    private const string ReportTitle = "Quarterly report";

    /// <summary>The footer text that numbers each page against the total.</summary>
    private const string PageOfTotal = "Page {page} of {pages}";

    /// <summary>One red pixel next to another, for the logo.</summary>
    private static readonly byte[] RedPixels = [0xFF, 0, 0, 0xFF, 0, 0];

    /// <summary>The footer that numbers each page against the total.</summary>
    private static readonly PdfPageTemplate NumberedFooter = new() { Footer = PdfPageBand.Of(new PdfPageBandText(PageOfTotal) { Alignment = PdfTableAlignment.Right }) };

    /// <summary>"Page {page} of {pages}" counts every page, whether the flow fills one page or several.</summary>
    /// <param name="words">The number of words in the body.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(OnePageWords)]
    [Arguments(SomePagesWords)]
    [Arguments(ManyPagesWords)]
    public async Task PageOfTotalCountsEveryPage(int words)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var pages = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(words))], CreateOptions(creator, NumberedFooter), CancellationToken.None);
        var pdf = creator.ToArray();

        for (var page = 0; page < pages; page++)
        {
            var text = await CreatedFiles.TextOfAsync(pdf, page);
            await Assert.That(text).Contains($"Page {page + 1} of {pages}");
        }

        await Assert.That(pages > 1).IsEqualTo(words > OnePageWords);
    }

    /// <summary>A second flow restarts its numbering and its section fields, while <c>{pages}</c> still counts the whole document.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SectionsRestartNumberingAndKeepDocumentTotal()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var first = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(OnePageWords))], CreateOptions(creator, NumberedFooter), CancellationToken.None);
        var appendix = new PdfPageTemplate { FirstPageNumber = 1, Footer = PdfPageBand.Of(new PdfPageBandText("A-{page} ({section-page}/{section-pages}) of {pages}")) };
        var second = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(SomePagesWords))], CreateOptions(creator, appendix), CancellationToken.None);
        var pdf = creator.ToArray();
        var total = first + second;

        await Assert.That(second).IsGreaterThan(1);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains($"Page 1 of {total}");
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, first)).Contains($"A-1 (1/{second}) of {total}");
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, total - 1)).Contains($"A-{second} ({second}/{second}) of {total}");
    }

    /// <summary>A different first page and different even pages each get their own header.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FirstAndEvenPagesUseTheirOwnHeaders()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var template = new PdfPageTemplate
        {
            DifferentFirstPage = true,
            FirstPageHeader = PdfPageBand.Of(new PdfPageBandText(CoverHeader)),
            DifferentOddAndEven = true,
            Header = PdfPageBand.Of(new PdfPageBandText(OddHeader)),
            EvenPageHeader = PdfPageBand.Of(new PdfPageBandText(EvenHeader) { Alignment = PdfTableAlignment.Right }),
        };
        var pages = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(ManyPagesWords))], CreateOptions(creator, template), CancellationToken.None);
        var pdf = creator.ToArray();
        var cover = await CreatedFiles.TextOfAsync(pdf, 0);

        await Assert.That(pages).IsGreaterThanOrEqualTo(ThreePages);
        await Assert.That(cover).Contains(CoverHeader);
        await Assert.That(cover).DoesNotContain(OddHeader);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, SecondPage)).Contains(EvenHeader);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, ThirdPage)).Contains(OddHeader);
    }

    /// <summary>The body ends above the footer and starts below the header, so no body ink lands in either band.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BodyNeverOverlapsHeaderOrFooter()
    {
        const int headerTop = (int)Margin;
        const int footerBottom = (int)(PageHeight - Margin);
        const int bandRows = (int)BandHeight;
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var empty = new PdfPageBand([]) { Height = BandHeight, Spacing = 0F };
        var withBands = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(SomePagesWords))], CreateOptions(creator, new() { Header = empty, Footer = empty }), CancellationToken.None);
        var render = RenderAt(creator.ToArray(), 0);

        var plain = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var withoutBands = PdfTextFlow.Add(plain, [new PdfFlowParagraph(Words(SomePagesWords))], CreateOptions(plain, null), CancellationToken.None);

        await Assert.That(HasInk(render, headerTop, headerTop + bandRows - 1)).IsFalse();
        await Assert.That(HasInk(render, footerBottom - bandRows + 1, footerBottom)).IsFalse();
        await Assert.That(HasInk(render, headerTop + bandRows, footerBottom - bandRows)).IsTrue();
        await Assert.That(withBands).IsGreaterThan(withoutBands);
    }

    /// <summary>A branded header shows its logo in the band and its rule below it, and the footer's rule sits above the footer.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BrandedReportDrawsLogoAndRules()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var logo = creator.AddRaster(new(PdfRasterFormat.Rgb24, LogoPixels, 1, RedPixels), PdfImageOptions.Default, CancellationToken.None);
        var rule = new PdfStroke(0F, 0F, 1F, RuleWidth);
        var template = new PdfPageTemplate
        {
            Header = new([new PdfPageBandImage(logo), new PdfPageBandText(ReportTitle) { Alignment = PdfTableAlignment.Right }]) { Height = BandHeight, Spacing = BandSpacing, Rule = rule },
            Footer = new([new PdfPageBandText(PageOfTotal) { Alignment = PdfTableAlignment.Center }]) { Height = BandHeight, Spacing = BandSpacing, Rule = rule },
        };
        _ = PdfTextFlow.Add(creator, [new PdfFlowHeading(1, "Summary"), new PdfFlowParagraph(Words(SomePagesWords))], CreateOptions(creator, template), CancellationToken.None);
        var pdf = creator.ToArray();
        var render = RenderAt(pdf, SecondPage);

        var logoPixel = CreationTestKit.PixelAt(render, (int)Margin + LogoInset, (int)(Margin + (BandHeight * Half)));
        var headerRule = CreationTestKit.PixelAt(render, (int)(PageWidth * Half), (int)(Margin + BandHeight + (BandSpacing * Half)));
        var footerRule = CreationTestKit.PixelAt(render, (int)(PageWidth * Half), (int)(PageHeight - Margin - BandHeight - (BandSpacing * Half)));

        await Assert.That(logoPixel.Red > Full && logoPixel.Blue < Empty).IsTrue().Because(logoPixel.ToString());
        await Assert.That(headerRule.Blue > Full && headerRule.Red < Empty).IsTrue().Because(headerRule.ToString());
        await Assert.That(footerRule.Blue > Full && footerRule.Red < Empty).IsTrue().Because(footerRule.ToString());
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, SecondPage)).Contains(ReportTitle);
        await CreationTestKit.CheckWithQpdfAsync("flow-branded-report", pdf, CancellationToken.None);
    }

    /// <summary>In a tagged PDF/UA document the header and footer are artifacts, so the claim still holds.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TaggedDocumentKeepsItsClaim()
    {
        var creator = new PdfDocumentCreator(new() { Title = "Tagged", Language = "en", Tagged = true, UaClaim = PdfUaConformance.Part2 });
        var template = NumberedFooter with { Header = PdfPageBand.Of(new PdfPageBandText("Header")) };
        _ = PdfTextFlow.Add(creator, [new PdfFlowHeading(1, "Title"), new PdfFlowParagraph(Words(SomePagesWords))], CreateOptions(creator, template), CancellationToken.None);
        var report = creator.Finish();
        var pdf = creator.ToArray();

        await Assert.That(report.ClaimsPdfUa).IsTrue().Because(string.Join(' ', report.Notes));
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains("Header");
    }

    /// <summary>Bands that do not fit, or that have bad sizes or colours, are refused before any page is added.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InvalidBandsThrow()
    {
        await Assert.That(static () => Flow(new() { Header = new([]) { Height = -1F } })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Flow(new() { Footer = new([]) { Height = PageHeight } })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Flow(new() { Footer = new([]) { Spacing = float.NaN } })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Flow(new() { Footer = new([]) { Inset = -1F } })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Flow(new() { Footer = new([]) { Inset = float.PositiveInfinity } })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Flow(new() { Header = new([]) { Background = new(OutOfRangeLevel, 0F, 0F) } })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Flow(new() { Footer = PdfPageBand.Of(new PdfPageBandText("a") { FontSize = 0F }) })).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Lays out a short flow with a template.</summary>
    /// <param name="template">The template.</param>
    /// <returns>The number of pages.</returns>
    private static int Flow(PdfPageTemplate template)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        return PdfTextFlow.Add(creator, [new PdfFlowParagraph("Body")], CreateOptions(creator, template), CancellationToken.None);
    }

    /// <summary>Makes the flow options of the test pages.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="template">The template, or <see langword="null"/>.</param>
    /// <returns>The options.</returns>
    private static PdfFlowOptions CreateOptions(PdfDocumentCreator creator, PdfPageTemplate? template) =>
        new(creator.EmbedFont(CreationTestKit.OpenFont())) { PageWidth = PageWidth, PageHeight = PageHeight, Margin = Margin, PageTemplate = template };

    /// <summary>Makes body text of numbered words.</summary>
    /// <param name="count">The number of words.</param>
    /// <returns>The text.</returns>
    private static string Words(int count) => string.Join(' ', Enumerable.Range(0, count).Select(static i => $"word{i:D3}"));

    /// <summary>Renders a page at one pixel per point.</summary>
    /// <param name="pdf">The document.</param>
    /// <param name="index">The zero-based page.</param>
    /// <returns>The pixels.</returns>
    private static RenderedImage RenderAt(byte[] pdf, int index)
    {
        using var page = new RenderTestPage(pdf);
        PdfPageRenderer.GetPixelSize(PdfDocumentPages.GetPage(page.Document, index), 0, 1F, out var width, out var height);
        return page.RenderTile(new(index, 1F, 0, 0, 0, PdfRenderFlags.None), width, height);
    }

    /// <summary>Determines whether any pixel in a band of rows is dark.</summary>
    /// <param name="image">The render.</param>
    /// <param name="top">The first row.</param>
    /// <param name="bottom">The last row.</param>
    /// <returns><see langword="true"/> when a dark pixel is found.</returns>
    private static bool HasInk(RenderedImage image, int top, int bottom)
    {
        for (var y = top; y <= bottom; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var pixel = CreationTestKit.PixelAt(image, x, y);
                if (pixel.Red < Dark && pixel.Green < Dark && pixel.Blue < Dark)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
