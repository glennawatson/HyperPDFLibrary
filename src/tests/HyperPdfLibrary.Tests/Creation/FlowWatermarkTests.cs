// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Watermarks from <see cref="PdfPageTemplate.Watermark"/> and <see cref="PdfPageCanvas.DrawWatermark(PdfWatermark)"/>.</summary>
public sealed class FlowWatermarkTests
{
    /// <summary>The width of the test pages.</summary>
    private const float PageWidth = 300F;

    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The page margin.</summary>
    private const float Margin = 20F;

    /// <summary>The size of the DRAFT text.</summary>
    private const float DraftSize = 60F;

    /// <summary>Half the side of the square searched for watermark pixels.</summary>
    private const int SearchRadius = 60;

    /// <summary>The width of the box watermark; its image is ten times wider than tall.</summary>
    private const float BoxWidth = 200F;

    /// <summary>The pixels of the box watermark's image across.</summary>
    private const int BoxPixels = 10;

    /// <summary>How far from the centre the box checks look, inside the box's half-length but outside its half-height.</summary>
    private const int Reach = 90;

    /// <summary>The number of words that fills several pages.</summary>
    private const int ManyWords = 600;

    /// <summary>The number of words in the text-flow comparison.</summary>
    private const int FlowWords = 900;

    /// <summary>The angle that stands the box upright.</summary>
    private const float Upright = 90F;

    /// <summary>Half opacity.</summary>
    private const float HalfOpacity = 0.5F;

    /// <summary>An opacity above 1, which is not valid.</summary>
    private const float TooOpaque = 1.5F;

    /// <summary>The red of a solid watermark pixel.</summary>
    private const byte Solid = 200;

    /// <summary>The highest green or blue level of a solid red pixel.</summary>
    private const byte Low = 60;

    /// <summary>The lowest green of a half-opaque red over white.</summary>
    private const byte HalfLow = 100;

    /// <summary>The highest green of a half-opaque red over white.</summary>
    private const byte HalfHigh = 160;

    /// <summary>One half, for the middle of a page.</summary>
    private const float Half = 0.5F;

    /// <summary>The column at the middle of a page.</summary>
    private const int MiddleX = (int)(PageWidth * Half);

    /// <summary>The row at the middle of a page.</summary>
    private const int MiddleY = (int)(PageHeight * Half);

    /// <summary>The watermark text.</summary>
    private const string Draft = "DRAFT";

    /// <summary>A solid red, so watermark pixels are easy to find.</summary>
    private static readonly PdfRgbColor Red = new(1F, 0F, 0F);

    /// <summary>One red pixel.</summary>
    private static readonly byte[] RedPixel = [0xFF, 0, 0];

    /// <summary>One blue pixel.</summary>
    private static readonly byte[] BluePixel = [0, 0, 0xFF];

    /// <summary>A row of red pixels for the box watermark.</summary>
    private static readonly byte[] RedRow = [.. Enumerable.Repeat(RedPixel, BoxPixels).SelectMany(static pixel => pixel)];

    /// <summary>A DRAFT watermark goes on every page of a multi-page report, at the centre of each page size.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PageWidth, PageHeight)]
    [Arguments(PageHeight, PageWidth)]
    public async Task DraftOnEveryPage(float width, float height)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var watermark = PdfWatermark.FromText(Draft) with { Color = Red, Opacity = 1F, Angle = 0F, FontSize = DraftSize };
        var options = new PdfFlowOptions(creator.EmbedFont(CreationTestKit.OpenFont())) { PageWidth = width, PageHeight = height, Margin = Margin, PageTemplate = new() { Watermark = watermark } };
        var pages = PdfTextFlow.Add(creator, [new PdfFlowParagraph(Words(ManyWords))], options, CancellationToken.None);
        var pdf = creator.ToArray();

        await Assert.That(pages).IsGreaterThan(1);
        for (var page = 0; page < pages; page++)
        {
            await Assert.That(CountRed(RenderAt(pdf, page), (int)(width * Half), (int)(height * Half))).IsGreaterThan(0);
        }
    }

    /// <summary>The watermark takes no space: the flow fills the same number of pages with and without it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WatermarkDoesNotChangeTextFlow()
    {
        var plain = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var marked = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var without = PdfTextFlow.Add(plain, [new PdfFlowParagraph(Words(FlowWords))], new(plain.EmbedFont(CreationTestKit.OpenFont())), CancellationToken.None);
        var markedOptions = new PdfFlowOptions(marked.EmbedFont(CreationTestKit.OpenFont())) { PageTemplate = new() { Watermark = PdfWatermark.FromText(Draft) } };
        var with = PdfTextFlow.Add(marked, [new PdfFlowParagraph(Words(FlowWords))], markedOptions, CancellationToken.None);

        await Assert.That(with).IsEqualTo(without);
        await Assert.That(await CreatedFiles.TextOfAsync(marked.ToArray(), 0)).Contains("word000");
    }

    /// <summary>Opacity blends the watermark with the page: a half-opaque red is pink, a solid one red.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OpacityBlendsWithThePage()
    {
        var solid = CreationTestKit.PixelAt(RenderBox(1F, 0F), MiddleX, MiddleY);
        var half = CreationTestKit.PixelAt(RenderBox(HalfOpacity, 0F), MiddleX, MiddleY);

        await Assert.That(IsRed(solid)).IsTrue().Because(solid.ToString());
        await Assert.That(half.Red > Solid && half.Green > HalfLow && half.Green < HalfHigh).IsTrue().Because(half.ToString());
    }

    /// <summary>A turned watermark covers the pixels its angle reaches: a wide box turned 90 degrees stands upright.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RotationTurnsTheWatermark()
    {
        var flat = RenderBox(1F, 0F);
        var upright = RenderBox(1F, Upright);

        await Assert.That(IsRed(CreationTestKit.PixelAt(flat, MiddleX + Reach, MiddleY))).IsTrue();
        await Assert.That(IsRed(CreationTestKit.PixelAt(flat, MiddleX, MiddleY - Reach))).IsFalse();
        await Assert.That(IsRed(CreationTestKit.PixelAt(upright, MiddleX + Reach, MiddleY))).IsFalse();
        await Assert.That(IsRed(CreationTestKit.PixelAt(upright, MiddleX, MiddleY - Reach))).IsTrue();
    }

    /// <summary>A page selection puts the watermark only on the chosen pages.</summary>
    /// <param name="selection">The selection.</param>
    /// <param name="first">Whether the first page should be marked.</param>
    /// <param name="second">Whether the second page should be marked.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfPageSelection.All, true, true)]
    [Arguments(PdfPageSelection.First, true, false)]
    [Arguments(PdfPageSelection.AllButFirst, false, true)]
    [Arguments(PdfPageSelection.Odd, true, false)]
    [Arguments(PdfPageSelection.Even, false, true)]
    public async Task SelectionPicksPages(PdfPageSelection selection, bool first, bool second)
    {
        var pdf = CreateBoxDocument(new(1F, 0F, selection));

        await Assert.That(IsRed(CreationTestKit.PixelAt(RenderAt(pdf, 0), MiddleX, MiddleY))).IsEqualTo(first);
        await Assert.That(IsRed(CreationTestKit.PixelAt(RenderAt(pdf, 1), MiddleX, MiddleY))).IsEqualTo(second);
    }

    /// <summary>A watermark behind the content leaves an image on the page visible; one in front covers it.</summary>
    /// <param name="placement">The placement.</param>
    /// <param name="redWins">Whether the watermark's red should show over the image.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfWatermarkPlacement.Behind, false)]
    [Arguments(PdfWatermarkPlacement.InFront, true)]
    public async Task PlacementOrdersAgainstExistingImages(PdfWatermarkPlacement placement, bool redWins)
    {
        const int imageRow = (int)(PageWidth * Half);
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var blue = creator.AddRaster(new(PdfRasterFormat.Rgb24, 1, 1, BluePixel), PdfImageOptions.Default, CancellationToken.None);
        var box = creator.AddRaster(new(PdfRasterFormat.Rgb24, 1, 1, RedPixel), PdfImageOptions.Default, CancellationToken.None);
        var watermark = PdfWatermark.FromImage(box) with { ImageWidth = PageWidth, Opacity = 1F, Angle = 0F, Placement = placement };
        var options = new PdfFlowOptions(creator.EmbedFont(CreationTestKit.OpenFont())) { PageWidth = PageWidth, PageHeight = PageHeight, Margin = 0F, PageTemplate = new() { Watermark = watermark } };
        _ = PdfTextFlow.Add(creator, [new PdfFlowImage(blue, "Blue", PageWidth) { Fit = PdfFlowImageFit.ScaleToWidth }], options, CancellationToken.None);
        var pixel = CreationTestKit.PixelAt(RenderAt(creator.ToArray(), 0), MiddleX, imageRow);

        await Assert.That(IsRed(pixel)).IsEqualTo(redWins).Because(pixel.ToString());
    }

    /// <summary>A page drawn directly can carry a watermark; a text watermark without a font is refused there.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CanvasDrawsWatermark()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var font = creator.EmbedFont(CreationTestKit.OpenFont());
        var canvas = creator.BeginPage(PageWidth, PageHeight);
        canvas.DrawWatermark(PdfWatermark.FromText(Draft) with { Font = font, Color = Red, Opacity = 1F, FontSize = DraftSize });
        _ = canvas.Finish();

        await Assert.That(() => DrawWithoutFont(creator)).Throws<ArgumentException>();
        await Assert.That(CountRed(RenderAt(creator.ToArray(), 0), MiddleX, MiddleY)).IsGreaterThan(0);
    }

    /// <summary>Bad watermark values are refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InvalidWatermarkThrows()
    {
        await Assert.That(static () => PdfWatermark.FromText(string.Empty)).Throws<ArgumentException>();
        await Assert.That(static () => PdfWatermark.FromText("a\nb")).Throws<ArgumentException>();
        await Assert.That(static () => CreateBoxDocument(new(TooOpaque, 0F, PdfPageSelection.All))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => CreateBoxDocument(new(1F, float.NaN, PdfPageSelection.All))).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Draws a text watermark with no font on a new page, which throws.</summary>
    /// <param name="creator">The document.</param>
    private static void DrawWithoutFont(PdfDocumentCreator creator)
    {
        var canvas = creator.BeginPage(PageWidth, PageHeight);
        try
        {
            canvas.DrawWatermark(PdfWatermark.FromText(Draft));
        }
        finally
        {
            canvas.Dispose();
        }
    }

    /// <summary>Renders the first page of a two-page flow with a wide red box watermark.</summary>
    /// <param name="opacity">The opacity.</param>
    /// <param name="angle">The angle.</param>
    /// <returns>The first page.</returns>
    private static RenderedImage RenderBox(float opacity, float angle) => RenderAt(CreateBoxDocument(new(opacity, angle, PdfPageSelection.All)), 0);

    /// <summary>Creates a two-page flow with a 200 by 20 point red box watermark at the page centre.</summary>
    /// <param name="box">The watermark's settings.</param>
    /// <returns>The document.</returns>
    private static byte[] CreateBoxDocument(BoxWatermark box)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var image = creator.AddRaster(new(PdfRasterFormat.Rgb24, BoxPixels, 1, RedRow), PdfImageOptions.Default, CancellationToken.None);
        var watermark = PdfWatermark.FromImage(image) with { ImageWidth = BoxWidth, Opacity = box.Opacity, Angle = box.Angle, Pages = box.Pages };
        var options = new PdfFlowOptions(creator.EmbedFont(CreationTestKit.OpenFont())) { PageWidth = PageWidth, PageHeight = PageHeight, PageTemplate = new() { Watermark = watermark } };
        _ = PdfTextFlow.Add(creator, [new PdfFlowParagraph("One"), new PdfFlowPageBreak(), new PdfFlowParagraph("Two")], options, CancellationToken.None);
        return creator.ToArray();
    }

    /// <summary>Counts red pixels in a square around a point.</summary>
    /// <param name="image">The render.</param>
    /// <param name="centerX">The centre column.</param>
    /// <param name="centerY">The centre row.</param>
    /// <returns>The count.</returns>
    private static int CountRed(RenderedImage image, int centerX, int centerY)
    {
        var count = 0;
        for (var y = Math.Max(0, centerY - SearchRadius); y < Math.Min(image.Height, centerY + SearchRadius); y++)
        {
            for (var x = Math.Max(0, centerX - SearchRadius); x < Math.Min(image.Width, centerX + SearchRadius); x++)
            {
                count += IsRed(CreationTestKit.PixelAt(image, x, y)) ? 1 : 0;
            }
        }

        return count;
    }

    /// <summary>Determines whether a pixel is solid red.</summary>
    /// <param name="pixel">The pixel.</param>
    /// <returns><see langword="true"/> for red.</returns>
    private static bool IsRed(PixelColor pixel) => pixel.Red > Solid && pixel.Green < Low && pixel.Blue < Low;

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

    /// <summary>The settings of the box watermark.</summary>
    /// <param name="Opacity">The opacity.</param>
    /// <param name="Angle">The angle in degrees.</param>
    /// <param name="Pages">The pages it goes on.</param>
    private readonly record struct BoxWatermark(float Opacity, float Angle, PdfPageSelection Pages);
}
