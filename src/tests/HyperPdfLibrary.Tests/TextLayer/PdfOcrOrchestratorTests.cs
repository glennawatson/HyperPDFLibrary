// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Composition;
using HyperPdfLibrary.Tests.Rendering;
using HyperPdfLibrary.TextLayer;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.TextLayer;

/// <summary>Checks finding image regions, sorting recognised words and writing them as a searchable layer.</summary>
public sealed class PdfOcrOrchestratorTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>The width of the scanned image, in points and pixels.</summary>
    private const int ImageWidth = 200;

    /// <summary>The height of the scanned image, in points and pixels.</summary>
    private const int ImageHeight = 100;

    /// <summary>The grey of the scanned image.</summary>
    private const byte ImageGray = 128;

    /// <summary>Where the recognised word starts in the region, in points.</summary>
    private const float WordLeft = 20F;

    /// <summary>Where the recognised word's top is in the region, in points.</summary>
    private const float WordTop = 30F;

    /// <summary>The recognised word's width, in points.</summary>
    private const float WordWidth = 60F;

    /// <summary>The recognised word's height, in points.</summary>
    private const float WordHeight = 14F;

    /// <summary>A confident recogniser's confidence.</summary>
    private const float Sure = 0.95F;

    /// <summary>An unsure recogniser's confidence.</summary>
    private const float Unsure = 0.2F;

    /// <summary>How far a placed word may be from the exact place.</summary>
    private const float Tolerance = 0.5F;

    /// <summary>The scale of the low pixel limit test.</summary>
    private const long FewPixels = 5000;

    /// <summary>Halves, for the middle pixel.</summary>
    private const int Halves = 2;

    /// <summary>The largest difference the rendered grey may have.</summary>
    private const int GrayTolerance = 3;

    /// <summary>The width of the placed-image page, before any turn.</summary>
    private const int PlacedPageWidth = 300;

    /// <summary>The height of the placed-image page, before any turn.</summary>
    private const int PlacedPageHeight = 400;

    /// <summary>The image's left edge in user space.</summary>
    private const int PlacedImageX = 50;

    /// <summary>The image's bottom edge in user space.</summary>
    private const int PlacedImageY = 100;

    /// <summary>
    /// The image's left edge on the page as shown. Turning a quarter clockwise puts the unturned page's bottom-left corner at
    /// the top left, so a point's distance up the page becomes its distance across.
    /// </summary>
    private const float RotatedImageLeft = PlacedImageY;

    /// <summary>The image's top edge on the page as shown: its distance from the unturned page's left edge.</summary>
    private const float RotatedImageTop = PlacedImageX;

    /// <summary>The crop box's left edge.</summary>
    private const int CropLeft = 20;

    /// <summary>The crop box's bottom edge.</summary>
    private const int CropBottom = 30;

    /// <summary>The crop box's right edge.</summary>
    private const int CropRight = 280;

    /// <summary>The crop box's top edge.</summary>
    private const int CropTop = 380;

    /// <summary>The recognised word.</summary>
    private const string Word = "Scanned";

    /// <summary>An image-only page is recognised, the word lands where the recogniser saw it, and the page becomes searchable.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ImageOnlyPageBecomesSearchable()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(), null);
        var regions = new List<PdfOcrRegion>();

        var reports = await PdfOcrOrchestrator.RecogniseAsync(document, (r, _) => Recognise(r, regions, Sure), null, CancellationToken.None);
        var report = reports.Single();
        var placed = report.Words.Single().Bounds;
        var region = regions.Single();

        await Assert.That(report.WordsWritten).IsEqualTo(1);
        await Assert.That(placed.Left).IsEqualTo(region.Bounds.Left + WordLeft).Within(Tolerance);
        await Assert.That(placed.Top).IsEqualTo(region.Bounds.Top + WordTop).Within(Tolerance);
        await Assert.That(region.Pixels.IsEmpty).IsTrue();
        var saved = PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default);
        await Assert.That(await Creation.CreatedFiles.TextOfAsync(saved, 0)).Contains(Word);
    }

    /// <summary>On a page with its own text, only the image is recognised, and words over the page's text or below the confidence are dropped.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MixedPagesDropDuplicatesAndUnsureWords()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(PdfParagraph.Of("Native words on the page")), null);
        var content = PdfDocumentTagged.GetMarkedContent(document, 0);
        var native = content.Glyphs[0].Bounds;

        var reports = await PdfOcrOrchestrator.RecogniseAsync(
            document,
            (r, _) => ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>(
            [
                new("Native", ToPixels(r, native), Sure),
                new("Faint", ToPixels(r, new(r.Bounds.Left + WordLeft, r.Bounds.Top + WordTop, r.Bounds.Left + WordLeft + WordWidth, r.Bounds.Top + WordTop + WordHeight)), Unsure),
            ]),
            new() { WriteTextLayer = false },
            CancellationToken.None);
        var report = reports.Single();

        await Assert.That(report.Regions.Single().Top).IsGreaterThan(native.Top);
        await Assert.That(report.DuplicateWords.Single().Text).IsEqualTo("Native");
        await Assert.That(report.LowConfidenceWords.Single().Text).IsEqualTo("Faint");
        await Assert.That(report.Words.Count).IsEqualTo(0);
    }

    /// <summary>A region that already has a text layer is not recognised again.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ExistingTextLayersAreNotRecognisedAgain()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(), null);
        var regions = new List<PdfOcrRegion>();
        _ = await PdfOcrOrchestrator.RecogniseAsync(document, (r, _) => Recognise(r, regions, Sure), new() { ExistingGlyphLimit = 0 }, CancellationToken.None);
        using var reopened = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
        var calls = new List<PdfOcrRegion>();

        var second = await PdfOcrOrchestrator.RecogniseAsync(reopened, (r, _) => Recognise(r, calls, Sure), new() { ExistingGlyphLimit = 0 }, CancellationToken.None);

        await Assert.That(calls.Count).IsEqualTo(0);
        await Assert.That(second.Single().RegionsWithText.Count).IsEqualTo(1);
    }

    /// <summary>With a renderer, the recogniser gets the region's pixels, within the pixel limit.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RegionsAreRenderedWithinThePixelLimit()
    {
        using var page = new RenderTestPage(await CreateAsync());
        var regions = new List<PdfOcrRegion>();
        var options = new PdfOcrOptions { Renderer = page.Renderer, MaximumPixels = FewPixels, WriteTextLayer = false };

        _ = await PdfOcrOrchestrator.RecogniseAsync(page.Document, (r, _) => Recognise(r, regions, Sure), options, CancellationToken.None);
        var region = regions.Single();
        var middle = (((region.PixelHeight / Halves) * region.PixelWidth) + (region.PixelWidth / Halves)) * RenderedImage.BytesPerPixel;

        await Assert.That((long)region.PixelWidth * region.PixelHeight).IsLessThanOrEqualTo(FewPixels);
        await Assert.That(region.Pixels.Length).IsEqualTo(region.PixelWidth * region.PixelHeight * RenderedImage.BytesPerPixel);
        await Assert.That((int)region.Pixels.Span[middle]).IsEqualTo(ImageGray).Within(GrayTolerance);
    }

    /// <summary>
    /// On a page turned a quarter, the region is the image as shown, the recogniser gets it upright, and the written word lands
    /// over the word the recogniser saw and can be found again after saving.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RotatedPagesAlignWithTheScan()
    {
        using var page = new RenderTestPage(CreatePlaced("/Rotate 90"));
        var regions = new List<PdfOcrRegion>();
        var options = new PdfOcrOptions { Renderer = page.Renderer };

        var report = (await PdfOcrOrchestrator.RecogniseAsync(page.Document, (r, _) => Recognise(r, regions, Sure), options, CancellationToken.None)).Single();
        var region = regions.Single();
        var placed = report.Words.Single().Bounds;
        using var reopened = PdfDocumentReader.Open(PdfCompactWriter.Save(page.Document.Objects, PdfCompactOptions.Default), null);
        var glyphs = PdfDocumentTagged.GetMarkedContent(reopened, 0).Glyphs;
        var (first, lastRight) = (glyphs[0].Bounds, glyphs[^1].Bounds.Right);
        var middle = (((region.PixelHeight / Halves) * region.PixelWidth) + (region.PixelWidth / Halves)) * RenderedImage.BytesPerPixel;

        await Assert.That(region.Bounds.Left).IsEqualTo(RotatedImageLeft).Within(Tolerance);
        await Assert.That(region.Bounds.Top).IsEqualTo(RotatedImageTop).Within(Tolerance);
        await Assert.That(region.Bounds.Width).IsEqualTo(ImageHeight).Within(Tolerance);
        await Assert.That(region.Bounds.Height).IsEqualTo(ImageWidth).Within(Tolerance);
        await Assert.That((int)region.Pixels.Span[middle]).IsEqualTo(ImageGray).Within(GrayTolerance);
        await Assert.That(await Creation.CreatedFiles.TextOfAsync(PdfCompactWriter.Save(page.Document.Objects, PdfCompactOptions.Default), 0)).Contains(Word);
        await Assert.That(first.Left).IsEqualTo(placed.Left).Within(WordHeight);
        await Assert.That(first.Top).IsEqualTo(placed.Top).Within(WordHeight);
        await Assert.That(lastRight).IsGreaterThan(first.Left);
    }

    /// <summary>
    /// On a cropped page, the region is measured from the crop box, the written word lands where the recogniser saw it, and the
    /// page renders the same with its invisible text layer.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CroppedPagesAlignWithTheScan()
    {
        using var page = new RenderTestPage(CreatePlaced($"/CropBox [{CropLeft} {CropBottom} {CropRight} {CropTop}]"));
        var regions = new List<PdfOcrRegion>();
        var original = page.RenderPage().Pixels;

        var report = (await PdfOcrOrchestrator.RecogniseAsync(page.Document, (r, _) => Recognise(r, regions, Sure), new() { Renderer = page.Renderer }, CancellationToken.None)).Single();
        var region = regions.Single();
        var placed = report.Words.Single().Bounds;
        var saved = PdfCompactWriter.Save(page.Document.Objects, PdfCompactOptions.Default);
        using var reopened = PdfDocumentReader.Open(saved, null);
        var glyph = PdfDocumentTagged.GetMarkedContent(reopened, 0).Glyphs[0].Bounds;
        using var layered = new RenderTestPage(saved);

        await Assert.That(layered.RenderPage().Pixels).IsEquivalentTo(original);
        await Assert.That(region.Bounds.Left).IsEqualTo(PlacedImageX - CropLeft).Within(Tolerance);
        await Assert.That(region.Bounds.Top).IsEqualTo(CropTop - PlacedImageY - ImageHeight).Within(Tolerance);
        await Assert.That(glyph.Left).IsEqualTo(placed.Left).Within(WordHeight);
        await Assert.That(glyph.Top).IsEqualTo(placed.Top).Within(WordHeight);
    }

    /// <summary>Confident words above or beside the page's own text are kept, not taken for duplicates.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WordsAwayFromThePageTextAreKept()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(PdfParagraph.Of("Native words on the page")), null);
        var native = PdfDocumentTagged.GetMarkedContent(document, 0).Glyphs[0].Bounds;
        var above = new PdfViewerRect(native.Left - WordLeft, native.Top - WordTop - WordHeight, native.Left + ImageWidth, native.Top - WordTop);
        var below = new PdfViewerRect(native.Left + WordLeft, native.Bottom + WordTop, native.Left + WordLeft + WordHeight, native.Bottom + WordTop + WordHeight);

        var report = (await PdfOcrOrchestrator.RecogniseAsync(
            document,
            (r, _) => ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>([new("Above", ToPixels(r, above), Sure), new("Below", ToPixels(r, below), Sure)]),
            new() { WriteTextLayer = false },
            CancellationToken.None)).Single();

        await Assert.That(report.Words.Select(static w => w.Text).ToArray()).IsEquivalentTo(["Above", "Below"]);
        await Assert.That(report.DuplicateWords.Count).IsEqualTo(0);
    }

    /// <summary>A page with no images is not reported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PagesWithoutImagesAreSkipped()
    {
        var creator = CompositionKit.CreateCreator(false);
        var (pdf, _) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("Only text")), null);
        using var document = PdfDocumentReader.Open(pdf, null);
        var calls = new List<PdfOcrRegion>();

        var reports = await PdfOcrOrchestrator.RecogniseAsync(document, (r, _) => Recognise(r, calls, Sure), null, CancellationToken.None);

        await Assert.That(reports.Count).IsEqualTo(0);
        await Assert.That(calls.Count).IsEqualTo(0);
    }

    /// <summary>An image the reader cannot decode is still recognised, with the place it is drawn as its region.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UndecodedImagesAreRecognisedWhereDrawn()
    {
        var pdf = new RenderTestPdf(PlacedPageWidth, PlacedPageHeight) { Content = $"q {ImageWidth} 0 0 {ImageHeight} {PlacedImageX} {PlacedImageY} cm /Im1 Do Q" };
        var image = pdf.AddStream($"/Type /XObject /Subtype /Image /Width {ImageWidth} /Height {ImageHeight} /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /JPXDecode", [0, 0, 0, 0]);
        pdf.Resources = $"/XObject << /Im1 {image} 0 R >>";
        using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
        var regions = new List<PdfOcrRegion>();

        _ = await PdfOcrOrchestrator.RecogniseAsync(document, (r, _) => Recognise(r, regions, Sure), new() { WriteTextLayer = false }, CancellationToken.None);

        await Assert.That(regions.Single().Bounds).IsEqualTo(new(PlacedImageX, PlacedPageHeight - PlacedImageY - ImageHeight, PlacedImageX + ImageWidth, PlacedPageHeight - PlacedImageY));
    }

    /// <summary>A renderer that cannot draw the page gives the recogniser a region with no pixels.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RegionsTheRendererCannotDrawHaveNoPixels()
    {
        using var other = new RenderTestPage(CreatePlaced(string.Empty));
        var creator = CompositionKit.CreateCreator(false);
        PdfBlock[] blocks = [PdfParagraph.Of("Cover"), PdfPageBreak.Instance];
        var (pdf, _) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, [.. blocks, .. ImageBlocks(creator)]), null);
        using var document = PdfDocumentReader.Open(pdf, null);
        var regions = new List<PdfOcrRegion>();

        _ = await PdfOcrOrchestrator.RecogniseAsync(document, (r, _) => Recognise(r, regions, Sure), new() { Renderer = other.Renderer, WriteTextLayer = false }, CancellationToken.None);

        await Assert.That(regions.Single().PageIndex).IsEqualTo(1);
        await Assert.That(regions.Single().Pixels.IsEmpty).IsTrue();
    }

    /// <summary>A cancelled token stops recognition.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CancellationStopsRecognition()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(), null);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.That(async () => await PdfOcrOrchestrator.RecogniseAsync(document, static (r, _) => Recognise(r, [], Sure), null, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Returns one word at a fixed place in the region, in its pixels, and records the region.</summary>
    /// <param name="region">The region.</param>
    /// <param name="regions">Receives the region.</param>
    /// <param name="confidence">The word's confidence.</param>
    /// <returns>The words.</returns>
    private static ValueTask<IReadOnlyList<PdfOcrWord>?> Recognise(PdfOcrRegion region, List<PdfOcrRegion> regions, float confidence)
    {
        regions.Add(region);
        var s = region.Scale;
        IReadOnlyList<PdfOcrWord> words = [new(Word, new(WordLeft * s, WordTop * s, (WordLeft + WordWidth) * s, (WordTop + WordHeight) * s), confidence)];
        return ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>(words);
    }

    /// <summary>Converts page bounds into a region's pixels.</summary>
    /// <param name="region">The region.</param>
    /// <param name="bounds">The bounds on the page.</param>
    /// <returns>The bounds in the region's pixels.</returns>
    private static PdfViewerRect ToPixels(PdfOcrRegion region, PdfViewerRect bounds)
    {
        var (left, top, scale) = (region.Bounds.Left, region.Bounds.Top, region.Scale);
        return new((bounds.Left - left) * scale, (bounds.Top - top) * scale, (bounds.Right - left) * scale, (bounds.Bottom - top) * scale);
    }

    /// <summary>Builds a page with a grey image drawn at a fixed place.</summary>
    /// <param name="pageEntries">Extra page entries, such as a rotation or crop box.</param>
    /// <returns>The file.</returns>
    private static byte[] CreatePlaced(string pageEntries)
    {
        var pdf = new RenderTestPdf(PlacedPageWidth, PlacedPageHeight) { Content = $"q {ImageWidth} 0 0 {ImageHeight} {PlacedImageX} {PlacedImageY} cm /Im1 Do Q", PageEntries = pageEntries };
        var pixels = new byte[ImageWidth * ImageHeight];
        Array.Fill(pixels, ImageGray);
        var image = pdf.AddStream($"/Type /XObject /Subtype /Image /Width {ImageWidth} /Height {ImageHeight} /ColorSpace /DeviceGray /BitsPerComponent 8", pixels);
        pdf.Resources = $"/XObject << /Im1 {image} 0 R >>";
        return pdf.ToBytes();
    }

    /// <summary>Composes an untagged page with blocks above a grey image.</summary>
    /// <param name="before">The blocks above the image.</param>
    /// <returns>The file.</returns>
    private static async Task<byte[]> CreateAsync(params PdfBlock[] before)
    {
        var creator = CompositionKit.CreateCreator(false);
        var (pdf, _) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, [.. before, .. ImageBlocks(creator)]), null);
        return pdf;
    }

    /// <summary>Makes the grey image block.</summary>
    /// <param name="creator">The document.</param>
    /// <returns>The block, alone.</returns>
    private static PdfBlock[] ImageBlocks(PdfDocumentCreator creator)
    {
        var pixels = new byte[ImageWidth * ImageHeight];
        Array.Fill(pixels, ImageGray);
        var image = PdfImageWriter.AddRaster(creator.Sink, new(PdfRasterFormat.Gray8, ImageWidth, ImageHeight, pixels));
        return [new PdfImageBlock(image) { Width = ImageWidth, Height = ImageHeight }];
    }
}
