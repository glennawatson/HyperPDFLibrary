// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Full-width band backgrounds, item insets and multi-line band text.</summary>
public sealed partial class FlowPageTemplateTests
{
    /// <summary>The inset of band items inside a full-width background.</summary>
    private const float ItemInset = 4F;

    /// <summary>The pixels in from a page edge where a fill is sampled.</summary>
    private const int EdgeSample = 1;

    /// <summary>The first line of the multi-line header.</summary>
    private const string FirstLine = "Acme Corp";

    /// <summary>The second line of the multi-line header.</summary>
    private const string SecondLine = "Annual review";

    /// <summary>The third line of the multi-line header.</summary>
    private const string ThirdLine = "Draft";

    /// <summary>A colour level above the allowed range.</summary>
    private const float OutOfRangeLevel = 2F;

    /// <summary>A red band background.</summary>
    private static readonly PdfRgbColor RedFill = new(1F, 0F, 0F);

    /// <summary>A background fills the band from page edge to page edge, and reaches the page edge outside the band only when asked.</summary>
    /// <param name="toEdge">Whether the background reaches the page edge.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BackgroundSpansThePageWidth(bool toEdge)
    {
        var band = new PdfPageBand([new PdfPageBandText(ReportTitle)]) { Height = BandHeight, Background = RedFill, BackgroundToEdge = toEdge };
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        _ = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(OnePageWords))], CreateOptions(creator, new() { Header = band, Footer = band }), CancellationToken.None);
        var render = RenderAt(creator.ToArray(), 0);
        const int headerRow = (int)(Margin + (BandHeight * Half));
        const int footerRow = (int)(PageHeight - Margin - (BandHeight * Half));

        await Assert.That(IsRed(CreationTestKit.PixelAt(render, EdgeSample, headerRow))).IsTrue();
        await Assert.That(IsRed(CreationTestKit.PixelAt(render, (int)PageWidth - EdgeSample, headerRow))).IsTrue();
        await Assert.That(IsRed(CreationTestKit.PixelAt(render, EdgeSample, footerRow))).IsTrue();
        await Assert.That(IsRed(CreationTestKit.PixelAt(render, EdgeSample, EdgeSample))).IsEqualTo(toEdge);
        await Assert.That(IsRed(CreationTestKit.PixelAt(render, EdgeSample, (int)PageHeight - EdgeSample))).IsEqualTo(toEdge);
    }

    /// <summary>An inset moves band items out of the page margins, into a full-width background.</summary>
    /// <param name="inset">The inset, or <see langword="null"/> to use the margins.</param>
    /// <param name="inMargin">Whether ink is expected in the left margin.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(ItemInset, true)]
    [Arguments(null, false)]
    public async Task InsetPlacesItemsInsideTheMargins(float? inset, bool inMargin)
    {
        var band = new PdfPageBand([new PdfPageBandText(ReportTitle)]) { Height = BandHeight, Inset = inset };
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        _ = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(OnePageWords))], CreateOptions(creator, new() { Header = band }), CancellationToken.None);
        var render = RenderAt(creator.ToArray(), 0);

        await Assert.That(HasInkInColumns(render, 0, (int)Margin - 1, (int)Margin, (int)(Margin + BandHeight))).IsEqualTo(inMargin);
    }

    /// <summary>Line breaks in band text start new lines, stacked in the band and each placed by the item's alignment.</summary>
    /// <param name="alignment">The item's alignment.</param>
    /// <param name="text">The text, with its kind of line break.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfTableAlignment.Left, $"{FirstLine}\n{SecondLine}\n{ThirdLine}")]
    [Arguments(PdfTableAlignment.Center, $"{FirstLine}\r\n{SecondLine}\r\n{ThirdLine}")]
    [Arguments(PdfTableAlignment.Right, $"{FirstLine}\r{SecondLine}\r{ThirdLine}")]
    public async Task LineBreaksStackTheLines(PdfTableAlignment alignment, string text)
    {
        var band = new PdfPageBand([new PdfPageBandText(text) { Alignment = alignment }]) { Height = BandHeight * ThreePages };
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        _ = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(OnePageWords))], CreateOptions(creator, new() { Header = band }), CancellationToken.None);
        var page = await CreatedFiles.TextOfAsync(creator.ToArray(), 0);
        var first = page.IndexOf(FirstLine, StringComparison.Ordinal);
        var second = page.IndexOf(SecondLine, StringComparison.Ordinal);
        var third = page.IndexOf(ThirdLine, StringComparison.Ordinal);

        await Assert.That(first).IsGreaterThanOrEqualTo(0);
        await Assert.That(second).IsGreaterThan(first);
        await Assert.That(third).IsGreaterThan(second);
        await Assert.That(page[first..second]).Contains('\n');
    }

    /// <summary>A sized logo and a coloured, sized title sit in the band, and a logo with no height is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SizedItemsDrawAndBadSizesThrow()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var logo = creator.AddRaster(new(PdfRasterFormat.Rgb24, LogoPixels, 1, RedPixels), PdfImageOptions.Default, CancellationToken.None);
        var title = new PdfPageBandText(ReportTitle) { Color = RedFill, FontSize = BandHeight * Half, Alignment = PdfTableAlignment.Center };
        var band = new PdfPageBand([new PdfPageBandImage(logo) { Height = BandHeight * Half }, title]) { Height = BandHeight };
        _ = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(OnePageWords))], CreateOptions(creator, new() { Header = band }), CancellationToken.None);
        var render = RenderAt(creator.ToArray(), 0);
        var logoPixel = CreationTestKit.PixelAt(render, (int)Margin + EdgeSample, (int)(Margin + (BandHeight * Half)));

        await Assert.That(IsRed(logoPixel)).IsTrue().Because(logoPixel.ToString());
        await Assert.That(static () => Flow(new() { Header = PdfPageBand.Of(new PdfPageBandImage(default) { Height = 0F }) })).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A line break turns into a line of its own, and every kind of break counts.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SplitLinesBreaksAtEveryKindOfLineBreak()
    {
        await Assert.That(PageBandWriter.SplitLines("one")).IsEquivalentTo(["one"]);
        await Assert.That(PageBandWriter.SplitLines("a\nb\r\nc\rd")).IsEquivalentTo(["a", "b", "c", "d"]);
        await Assert.That(PageBandWriter.SplitLines("a\n")).IsEquivalentTo(["a", string.Empty]);
    }

    /// <summary>Determines whether a pixel is the red fill.</summary>
    /// <param name="pixel">The pixel.</param>
    /// <returns><see langword="true"/> for red.</returns>
    private static bool IsRed(PixelColor pixel) => pixel.Red > Full && pixel.Green < Empty && pixel.Blue < Empty;

    /// <summary>Determines whether any pixel in a box is dark.</summary>
    /// <param name="image">The render.</param>
    /// <param name="left">The first column.</param>
    /// <param name="right">The last column.</param>
    /// <param name="top">The first row.</param>
    /// <param name="bottom">The last row.</param>
    /// <returns><see langword="true"/> when a dark pixel is found.</returns>
    private static bool HasInkInColumns(RenderedImage image, int left, int right, int top, int bottom)
    {
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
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
