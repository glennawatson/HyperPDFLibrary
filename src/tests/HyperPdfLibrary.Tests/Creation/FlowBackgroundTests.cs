// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Full-bleed backgrounds from <see cref="PdfPageBackground"/>, on flow pages and on pages drawn directly.</summary>
public sealed class FlowBackgroundTests
{
    /// <summary>The width of the small test pages.</summary>
    private const float PageWidth = 300F;

    /// <summary>The height of the small test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The width of an A4 page.</summary>
    private const float A4Width = 595.28F;

    /// <summary>The height of an A4 page.</summary>
    private const float A4Height = 841.89F;

    /// <summary>A narrow margin.</summary>
    private const float NarrowMargin = 20F;

    /// <summary>A wide margin.</summary>
    private const float WideMargin = 60F;

    /// <summary>The default flow margin.</summary>
    private const float DefaultMargin = 72F;

    /// <summary>The size of the edge strips.</summary>
    private const float StripSize = 50F;

    /// <summary>The size of the thin banner on later pages.</summary>
    private const float BannerSize = 10F;

    /// <summary>The number of words that fills more than one page at every tested size.</summary>
    private const int ManyWords = 1200;

    /// <summary>A pixel's distance from a strip's inner edge, so smoothing does not blur the check.</summary>
    private const int EdgeGap = 2;

    /// <summary>The x of a pixel inside the edge strips but away from the corners.</summary>
    private const int StripColumn = 10;

    /// <summary>The width of the directly drawn page.</summary>
    private const float CanvasWidth = 200F;

    /// <summary>The height of the directly drawn page.</summary>
    private const float CanvasHeight = 100F;

    /// <summary>The left and bottom of a rectangle that starts outside the page.</summary>
    private const float Outside = -10F;

    /// <summary>The width of that rectangle, ending 50 points into the page.</summary>
    private const float RectangleWidth = 60F;

    /// <summary>The height of that rectangle, ending past the top of the page.</summary>
    private const float RectangleHeight = 220F;

    /// <summary>The rectangle's right edge on the page.</summary>
    private const int RectangleRight = 50;

    /// <summary>The level above which a channel counts as full.</summary>
    private const byte Full = 200;

    /// <summary>The level below which a channel counts as empty.</summary>
    private const byte Empty = 60;

    /// <summary>One half, for the middle of a page.</summary>
    private const float Half = 0.5F;

    /// <summary>A colour level above 1, which is not valid.</summary>
    private const float TooBright = 2F;

    /// <summary>The body text of short flows.</summary>
    private const string Body = "Body";

    /// <summary>The background colour of the tests: pure green.</summary>
    private static readonly PdfRgbColor Green = new(0F, 1F, 0F);

    /// <summary>A background colour reaches all four corners of every page, whatever the page size, orientation and margin.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    /// <param name="margin">The margin.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PageWidth, PageHeight, NarrowMargin)]
    [Arguments(PageHeight, PageWidth, WideMargin)]
    [Arguments(A4Width, A4Height, DefaultMargin)]
    public async Task ColorReachesEveryEdgeOnEveryPage(float width, float height, float margin)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var options = new PdfFlowOptions(creator.EmbedFont(CreationTestKit.OpenFont()))
        {
            PageWidth = width,
            PageHeight = height,
            Margin = margin,
            PageTemplate = new() { Background = new() { Color = Green } },
        };
        var pages = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(ManyWords))], options, CancellationToken.None);
        var pdf = creator.ToArray();

        await Assert.That(pages).IsGreaterThan(1);
        for (var page = 0; page < pages; page++)
        {
            var render = RenderAt(pdf, page);
            foreach (var (x, y) in Corners(render))
            {
                await Assert.That(IsGreen(CreationTestKit.PixelAt(render, x, y))).IsTrue().Because(render.Describe(x, y));
            }
        }
    }

    /// <summary>An edge strip covers its edge to the page boundary and stops at its size; the page keeps only a media box, so nothing trims it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EdgeBandStopsAtItsSizeWithNoTrimBoxes()
    {
        const int strip = (int)StripSize;
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var background = new PdfPageBackground { Bands = [new(PdfPageEdge.Top, StripSize, Green), new(PdfPageEdge.Right, StripSize, Green)] };
        _ = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Body)], CreateOptions(creator, new() { Background = background }), CancellationToken.None);
        var pdf = creator.ToArray();
        var render = RenderAt(pdf, 0);

        await Assert.That(IsGreen(CreationTestKit.PixelAt(render, 0, 0))).IsTrue();
        await Assert.That(IsGreen(CreationTestKit.PixelAt(render, StripColumn, strip - EdgeGap))).IsTrue();
        await Assert.That(IsGreen(CreationTestKit.PixelAt(render, StripColumn, strip + EdgeGap))).IsFalse();
        await Assert.That(IsGreen(CreationTestKit.PixelAt(render, render.Width - 1, render.Height - 1))).IsTrue();
        await Assert.That(IsGreen(CreationTestKit.PixelAt(render, render.Width - strip - EdgeGap, render.Height - 1))).IsFalse();

        using var page = new RenderTestPage(pdf);
        var info = PdfDocumentPages.GetPage(page.Document, 0);
        var media = new PdfRectangle(0F, 0F, PageWidth, PageHeight);
        await Assert.That(info.MediaBox).IsEqualTo(media);
        await Assert.That(info.CropBox).IsEqualTo(media);
        await Assert.That(info.TrimBox).IsEqualTo(media);
        await Assert.That(info.BleedBox).IsEqualTo(media);
    }

    /// <summary>A cover page gets its own full background while later pages get a thin banner, and both sit under the text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CoverPageUsesFirstPageBackground()
    {
        const int middleX = (int)(PageWidth * Half);
        const int middleY = (int)(PageHeight * Half);
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var banner = new PdfPageBackground { Bands = [new(PdfPageEdge.Top, BannerSize, Green)] };
        var template = new PdfPageTemplate { DifferentFirstPage = true, FirstPageBackground = new() { Color = Green }, Background = banner };
        _ = PdfTextFlow.Add(creator, [new PdfFlowHeading(1, "Cover"), new PdfFlowPageBreak(), new PdfFlowParagraph(Body)], CreateOptions(creator, template), CancellationToken.None);
        var pdf = creator.ToArray();
        var cover = RenderAt(pdf, 0);
        var body = RenderAt(pdf, 1);

        await Assert.That(IsGreen(CreationTestKit.PixelAt(cover, middleX, middleY))).IsTrue();
        await Assert.That(IsGreen(CreationTestKit.PixelAt(body, middleX, (int)(BannerSize * Half)))).IsTrue();
        await Assert.That(IsGreen(CreationTestKit.PixelAt(body, middleX, middleY))).IsFalse();
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains("Cover");
    }

    /// <summary>A page drawn directly can paint the same background; a rectangle that starts outside the page is cut off at the edge.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CanvasDrawsBackgroundRectangles()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var canvas = creator.BeginPage(CanvasWidth, CanvasHeight);
        canvas.DrawBackground(new() { Rectangles = [new(Outside, Outside, RectangleWidth, RectangleHeight, Green)] });
        _ = canvas.Finish();
        var render = RenderAt(creator.ToArray(), 0);

        await Assert.That(IsGreen(CreationTestKit.PixelAt(render, 0, 0))).IsTrue();
        await Assert.That(IsGreen(CreationTestKit.PixelAt(render, RectangleRight - EdgeGap, render.Height - 1))).IsTrue();
        await Assert.That(IsGreen(CreationTestKit.PixelAt(render, RectangleRight + EdgeGap, (int)(CanvasHeight * Half)))).IsFalse();
    }

    /// <summary>Bad colours and sizes are refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InvalidBackgroundThrows()
    {
        await Assert.That(static () => Flow(new() { Color = new(TooBright, 0F, 0F) })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Flow(new() { Bands = [new(PdfPageEdge.Top, -1F, Green)] })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Flow(new() { Rectangles = [new(0F, 0F, -1F, 1F, Green)] })).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Lays out a short flow with a background.</summary>
    /// <param name="background">The background.</param>
    /// <returns>The number of pages.</returns>
    private static int Flow(PdfPageBackground background)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        return PdfTextFlow.Add(creator, [new PdfFlowParagraph(Body)], CreateOptions(creator, new() { Background = background }), CancellationToken.None);
    }

    /// <summary>Makes the flow options of the small test pages.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="template">The template.</param>
    /// <returns>The options.</returns>
    private static PdfFlowOptions CreateOptions(PdfDocumentCreator creator, PdfPageTemplate template) =>
        new(creator.EmbedFont(CreationTestKit.OpenFont())) { PageWidth = PageWidth, PageHeight = PageHeight, Margin = NarrowMargin, PageTemplate = template };

    /// <summary>Gets the four corner pixels of a render.</summary>
    /// <param name="image">The render.</param>
    /// <returns>The corners.</returns>
    private static (int X, int Y)[] Corners(RenderedImage image) => [(0, 0), (image.Width - 1, 0), (0, image.Height - 1), (image.Width - 1, image.Height - 1)];

    /// <summary>Determines whether a pixel is the background green.</summary>
    /// <param name="pixel">The pixel.</param>
    /// <returns><see langword="true"/> for green.</returns>
    private static bool IsGreen(PixelColor pixel) => pixel.Green > Full && pixel.Red < Empty && pixel.Blue < Empty;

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
}
