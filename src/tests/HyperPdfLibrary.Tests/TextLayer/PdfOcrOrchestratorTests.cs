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

    /// <summary>Composes an untagged page with blocks above a grey image.</summary>
    /// <param name="before">The blocks above the image.</param>
    /// <returns>The file.</returns>
    private static async Task<byte[]> CreateAsync(params PdfBlock[] before)
    {
        var creator = CompositionKit.CreateCreator(false);
        var pixels = new byte[ImageWidth * ImageHeight];
        Array.Fill(pixels, ImageGray);
        var image = PdfImageWriter.AddRaster(creator.Sink, new(PdfRasterFormat.Gray8, ImageWidth, ImageHeight, pixels));
        PdfBlock[] blocks = [.. before, new PdfImageBlock(image) { Width = ImageWidth, Height = ImageHeight }];
        var (pdf, _) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, blocks), null);
        return pdf;
    }
}
