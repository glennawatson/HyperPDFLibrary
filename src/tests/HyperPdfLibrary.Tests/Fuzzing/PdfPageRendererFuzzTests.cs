// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page rendering, export, thumbnails and tile targets against generated page dimensions and colours.</summary>
public sealed class PdfPageRendererFuzzTests
{
    /// <summary>Fills a unit square in the page's current colour.</summary>
    private const string Square = "0 0 1 1 re f";

    /// <summary>The largest page side in points.</summary>
    private const int MaxSide = 16;

    /// <summary>Each rendered pixel holds four channels.</summary>
    private const int Channels = 4;

    /// <summary>The PNG header offset of the first dimension.</summary>
    private const int WidthOffset = 16;

    /// <summary>The PNG density for one pixel per point.</summary>
    private const float ScreenDpi = 72;

    /// <summary>The number of distinct exact page matrices needed to exceed the picture-count limit.</summary>
    private const int ZoomLevels = 34;

    /// <summary>The display resolution and the separate full-resolution SVG recording.</summary>
    private const int ExportBands = 2;

    /// <summary>A full cache evicts the old page on a low byte budget and never retains a stale layer version.</summary>
    [Test]
    public void StalePicturesAndLowBudgets() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, promote) =>
    {
        using var doc = ManagedTestRegistration.Open(TestPdf.Create(ExportBands), null);
        using var renderer = new PdfPageRenderer(doc, PdfRenderOptions.Default with { PictureCacheBytes = 0 });
        var first = new PdfTileRequest(0, 1, seed, 0, 0, PdfRenderFlags.None);
        var next = first with { PageIndex = 1 };
        if (!renderer.Prepare(first, CancellationToken.None) || renderer.PictureBytes <= 0
            || !(promote ? renderer.Prepare(next, CancellationToken.None) : renderer.PrepareAhead(next, CancellationToken.None)) || renderer.PictureCount != 1)
        {
            return false;
        }

        PdfDocumentPageContent.InvalidatePageContent(doc);
        return renderer.Prepare(promote ? next : first, CancellationToken.None) && renderer.PictureCount == 1 && renderer.PictureBytes > 0;
    });

    /// <summary>Paused, cancelled and retired recordings are distinct from a successfully drawn page.</summary>
    [Test]
    public void ProgressiveStatusesSurviveOwnerChanges() => Gen.Byte.Sample(static seed =>
    {
        var pdf = new RenderTestPdf(1, 1) { Content = string.Concat(Enumerable.Repeat("q Q ", ProgressiveRecording.SliceOperators + seed)) };
        using var doc = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        var renderer = new PdfPageRenderer(doc);
        var pixels = new byte[Channels];
        using var target = new ManagedRenderTarget(pixels, 1, 1, Channels);
        var request = new PdfTileRequest(0, 1, 0, 0, 0, PdfRenderFlags.None);
        var tile = new PdfTileTarget(pixels, 1, 1, Channels);
        var paused = renderer.RenderProgressive(request, tile, static () => true, CancellationToken.None);
        var cancelled = renderer.RenderProgressiveToTarget(request, target, null, new(true));
        var done = renderer.RenderProgressive(request, tile, static () => false, CancellationToken.None);
        var cache = renderer.Cache;
        var page = PdfDocumentPages.GetPage(doc, 0);
        var entry = new PagePictures(0, seed);
        entry.Acquire();
        _ = entry.ContinueContent(cache, page, false, static () => true, CancellationToken.None);
        var stopped = !renderer.PrepareEntry(entry, cache, page, request.Flags, new(true));
        renderer.Dispose();
        var completed = renderer.PrepareEntry(entry, cache, page, request.Flags, CancellationToken.None);
        entry.Retire();
        entry.Release();
        var partial = new PagePictures(0, seed);
        _ = partial.ContinueContent(cache, page, false, static () => true, CancellationToken.None);
        partial.Retire();
        return paused == PdfRenderStatus.Paused && cancelled == PdfRenderStatus.Cancelled && done == PdfRenderStatus.Done
            && completed && stopped && entry.HeldBytes == 0 && partial.HeldBytes == 0;
    });

    /// <summary>Invalid resolutions and PostScript page lists are rejected without writing a header.</summary>
    [Test]
    public void InvalidExportArguments() => Gen.Byte.Sample(static seed =>
    {
        using var doc = ManagedTestRegistration.Open(new RenderTestPdf(1, seed + 1).ToBytes(), null);
        using var renderer = new PdfPageRenderer(doc);
        using var output = new MemoryStream();
        foreach (var dpi in new[] { float.NaN, float.PositiveInfinity, -(float)seed })
        {
            try
            {
                _ = renderer.RenderPng(0, PdfPngOptions.Default with { Dpi = dpi }, CancellationToken.None);
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                // An invalid resolution cannot size the pixel buffer.
            }
        }

        foreach (var pages in new int[][] { [], [0, 0] })
        {
            try
            {
                _ = renderer.WritePostScript(pages, PdfRenderFlags.None, PdfPostScriptOptions.Eps, output, CancellationToken.None);
                return false;
            }
            catch (ArgumentException)
            {
                // Encapsulated PostScript represents exactly one page.
            }
        }

        return output.Length == 0;
    });

    /// <summary>Unusable embedded thumbnails are ignored when a page can still be rendered.</summary>
    [Test]
    public void InvalidThumbnailsFallBackToContent() => Gen.Byte.Sample(static sample =>
    {
        string[] entries = [string.Empty, "/Width 1 /Height 1 /BitsPerComponent 1 /ImageMask true", "/Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /UnknownImageFilter"];
        foreach (var entry in entries)
        {
            var pdf = new RenderTestPdf(1, 1) { Content = "0 0 1 rg 0 0 1 1 re f" };
            var image = pdf.AddStream(entry, [sample]);
            pdf.PageEntries = $"/Thumb {image} 0 R";
            using var doc = ManagedTestRegistration.Open(pdf.ToBytes(), null);
            using var renderer = new PdfPageRenderer(doc);
            var pixels = new byte[Channels];
            if (renderer.GetEmbeddedThumbnail(0) is not null || !renderer.RenderThumbnail(0, 1, new(pixels, 1, 1, Channels))
                || pixels[0] != byte.MaxValue || pixels[1] != 0)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>An unfinished prefetch holds off drawing; the fast path reports cancellation through the returned operation.</summary>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PrefetchControlsRendering(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        using var doc = ManagedTestRegistration.Open(new RenderTestPdf(seed + 1, 1).ToBytes(), null);
        using var renderer = new PdfPageRenderer(doc);
        var pixels = new byte[Channels];
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rendering = renderer.RenderAfterAsync(new(ready.Task), new(0, 1, seed, 0, 0, PdfRenderFlags.None), pixels, 1, 1, Channels, cancellationToken);
        if (rendering.IsCompleted || renderer.PictureCount != 0)
        {
            return false;
        }

        ready.SetResult();
        if (!await rendering || renderer.PictureCount != 1)
        {
            return false;
        }

        var stop = new CancellationToken(true);
        foreach (var index in new[] { 0, -1 })
        {
            var cancelled = renderer.RenderAsync(new(index, 1, 0, 0, 0, PdfRenderFlags.None), pixels, 1, 1, Channels, stop);
            try
            {
                _ = await cancelled;
                return false;
            }
            catch (OperationCanceledException exception) when (exception.CancellationToken == stop)
            {
                // Both paths preserve the cancellation token.
            }
        }

        return true;
    });

    /// <summary>A missing host backend is reported to the caller, not treated as a missing page.</summary>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The test task.</returns>
    [Test]
    public Task MissingDrawingBackendThrows(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        var pdf = new RenderTestPdf(1, seed + 1) { Content = Square };
        using var doc = PdfDocumentReader.OpenWith(pdf.ToBytes(), new PdfDrawingServices(new()).PasswordlessOpenOptions);
        using var renderer = new PdfPageRenderer(doc);
        try
        {
            _ = await renderer.RenderAsync(new(0, 1, 0, 0, 0, PdfRenderFlags.None), new byte[Channels], 1, 1, Channels, cancellationToken);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    });

    /// <summary>Distinct exact matrices keep separate pictures while repeated draws reuse their entries and the count stays bounded.</summary>
    [Test]
    public void ExactMatrixPicturesAreBounded() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (gray, claim) =>
    {
        var pdf = new RenderTestPdf(1, 1);
        var image = pdf.AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray", [gray]);
        pdf.Resources = $"/XObject << /Im {image} 0 R >>";
        pdf.Content = "/Im Do";
        ConformancePdf.Intent(pdf, ConformancePdf.PdfASubtype, ConformancePdf.CmykProfile(), ConformancePdf.CmykComponents);
        if (claim)
        {
            ConformancePdf.Claim(pdf, 1, "B", null);
        }

        using var doc = SkiaTestRegistration.Open(pdf.ToBytes(), null);
        var options = PdfRenderOptions.Default with { Quality = new() { MinimumLineWidth = 1 } };
        using var renderer = new PdfPageRenderer(doc, options);
        var previousBytes = renderer.PictureBytes;
        for (var scale = 1; scale <= ZoomLevels; scale++)
        {
            var flags = claim ? PdfRenderFlags.None : PdfRenderFlags.OutputIntent;
            var request = new PdfTileRequest(0, scale, gray, 0, 0, flags);
            if (!renderer.Prepare(request, CancellationToken.None) || !renderer.PrepareAhead(request, CancellationToken.None)
                || renderer.PictureBytes < previousBytes)
            {
                return false;
            }

            previousBytes = renderer.PictureBytes;
        }

        var intent = PdfDocumentOutputIntentRendering.GetOutputIntentRenderCache(doc)!;
        return renderer.GetOrCreateIntent(intent).DeviceColors == intent.DeviceColors && renderer.PictureCount > 1 && renderer.PictureCount < ZoomLevels && previousBytes > 0
            && PdfRenderOptions.DefaultPictureCacheBytes == options.PictureCacheBytes && PdfRenderOptions.DefaultImageCacheBytes == options.ImageCacheBytes;
    });

    /// <summary>An unsupported draw fails consistently through buffer, target, PNG and SVG entry points.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task UnsupportedDrawsFailWithoutOutput(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        using var gate = new ManualResetEventSlim(true);
        using var signal = new SemaphoreSlim(0);
        var backend = new PagePicturesRecordingStallTests.GateBackend(new ManagedRenderBackend(), gate, signal) { Session = new PdfDrawingSessionFuzzTests.OpaqueSession() };
        var services = new PdfDrawingServices(new() { Backend = backend });
        var pdf = new RenderTestPdf(seed + 1, 1) { Content = Square };
        using var doc = PdfDocumentReader.OpenWith(pdf.ToBytes(), services.PasswordlessOpenOptions);
        using var renderer = new PdfPageRenderer(doc);
        var pixels = new byte[Channels];
        var request = new PdfTileRequest(0, 1, seed, 0, 0, PdfRenderFlags.None);
        using var target = new ManagedRenderTarget(pixels, 1, 1, Channels);
        if (renderer.RenderProgressive(request, new(pixels, 1, 1, Channels), null, cancellationToken) != PdfRenderStatus.Failed
            || renderer.RenderProgressiveToTarget(request, target, null, cancellationToken) != PdfRenderStatus.Failed)
        {
            return false;
        }

        var settings = PdfPngOptions.Default with { Dpi = ScreenDpi, Flags = PdfRenderFlags.None };
        await using var output = new MemoryStream();
        if (await renderer.WriteSvgAsync(0, PdfRenderFlags.None, output, cancellationToken)
            || await renderer.WriteSvgAsync(-1, PdfRenderFlags.None, output, cancellationToken) || output.Length != 0)
        {
            return false;
        }

        try
        {
            _ = SyncPng(renderer, settings, cancellationToken);
            return false;
        }
        catch (InvalidOperationException)
        {
            // The page and its pixel buffer were valid, but the opaque backend rejected the draw.
        }

        try
        {
            _ = await renderer.RenderPngAsync(0, settings, cancellationToken);
            return false;
        }
        catch (InvalidOperationException)
        {
            return renderer.PictureCount == ExportBands && renderer.PictureBytes > 0;
        }
    });

    /// <summary>Disposed renderers and disposed documents reject drawing, preparing and exporting through each public entry point.</summary>
    [Test]
    public void DisposedOwnersRejectRequests() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, closeRenderer) =>
    {
        var doc = ManagedTestRegistration.Open(new RenderTestPdf(seed + 1, 1).ToBytes(), null);
        var renderer = new PdfPageRenderer(doc);
        using IDisposable remaining = closeRenderer ? doc : renderer;
        var request = new PdfTileRequest(0, 1, 0, 0, 0, PdfRenderFlags.None);
        var pixels = new byte[Channels];
        using var target = new ManagedRenderTarget(pixels, 1, 1, Channels);
        if (closeRenderer)
        {
            renderer.Dispose();
            renderer.ReleaseRecordedPages();
        }
        else
        {
            doc.Dispose();
        }

        Action[] operations =
        [
            () => renderer.GetOrCreateIntent(renderer.Cache),
            () => renderer.Render(request, new(pixels, 1, 1, Channels)), () => renderer.RenderToTarget(request, target),
            () => renderer.RenderProgressive(request, new(pixels, 1, 1, Channels), null, CancellationToken.None),
            () => renderer.RenderProgressiveToTarget(request, target, null, CancellationToken.None),
            () => renderer.Prepare(request, CancellationToken.None), () => renderer.RenderPng(0, PdfPngOptions.Default, CancellationToken.None),
            () => renderer.WriteSvg(0, PdfRenderFlags.None, Stream.Null),
            () => renderer.WritePostScript([0], PdfRenderFlags.None, PdfPostScriptOptions.Document, Stream.Null, CancellationToken.None),
        ];
        foreach (var operation in operations)
        {
            try
            {
                operation();
                return false;
            }
            catch (ObjectDisposedException)
            {
                // No draw or export is allowed after either owner closes.
            }
        }

        return true;
    });

    /// <summary>Padded direct targets and progressive recordings match the ordinary buffer and asynchronous render.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task TargetsAndRecordingsAgree(CancellationToken cancellationToken) => Gen.Select(Gen.Int[1, MaxSide], Gen.Byte, Gen.Bool).SampleAsync(async (side, seed, rotate) =>
    {
        var pdf = new RenderTestPdf(side, side) { Content = $"0 0 1 rg 0 0 {side} {side} re f" };
        using var document = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        var request = new PdfTileRequest(0, 1, rotate ? 1 : 0, 0, 0, (PdfRenderFlags)seed);
        var options = PdfRenderOptions.Default with { PictureCacheBytes = seed, SimulateOverprint = rotate };
        using var renderer = new PdfPageRenderer(document, options);
        var stride = (side + 1) * Channels;
        var expected = new byte[stride * side];
        var actual = new byte[expected.Length];
        using var target = new ManagedRenderTarget(actual, side, side, stride);
        if (!renderer.PrepareAhead(request, cancellationToken) || !renderer.Prepare(request, cancellationToken)
            || !await renderer.RenderAsync(request, expected, side, side, stride, cancellationToken)
            || !renderer.RenderToTarget(request, target) || !expected.AsSpan().SequenceEqual(actual))
        {
            return false;
        }

        renderer.ReleaseRecordedPages();
        actual.AsSpan().Clear();
        var tile = new PdfTileTarget(actual, side, side, stride);
        if (renderer.RenderProgressive(request, tile, null, cancellationToken) != PdfRenderStatus.Done || !actual.AsSpan().SequenceEqual(expected))
        {
            return false;
        }

        actual.AsSpan().Clear();
        var invalid = request with { PageIndex = -1 };
        return renderer.RenderProgressiveToTarget(request, target, null, cancellationToken) == PdfRenderStatus.Done && expected.AsSpan().SequenceEqual(actual)
            && !renderer.RenderToTarget(invalid, target) && renderer.RenderProgressiveToTarget(invalid, target, null, cancellationToken) == PdfRenderStatus.Failed
            && renderer.RenderProgressive(request, default, null, cancellationToken) == PdfRenderStatus.Failed && !renderer.Render(invalid, tile)
            && !renderer.Prepare(invalid, cancellationToken) && !await renderer.RenderAsync(invalid, actual, side, side, stride, cancellationToken);
    });

    /// <summary>Thumbnails use the embedded gray value when present and the blue page otherwise.</summary>
    [Test]
    public void ThumbnailsHonorTheSource() => Gen.Select(Gen.Int[1, MaxSide], Gen.Byte, Gen.Bool).Sample(static (side, gray, embed) =>
    {
        var pdf = new RenderTestPdf(side, side) { Content = $"0 0 1 rg 0 0 {side} {side} re f" };
        if (embed)
        {
            var thumb = pdf.AddStream("/Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", [gray]);
            pdf.PageEntries = $"/Thumb {thumb} 0 R";
        }

        using var document = SkiaTestRegistration.Open(pdf.ToBytes(), null);
        using var renderer = new PdfPageRenderer(document);
        using var image = renderer.GetEmbeddedThumbnail(0);
        var page = PdfDocumentPages.GetPage(document, 0);
        PdfPageRenderer.GetThumbnailSize(page, side, out var width, out var height);
        var pixels = new byte[width * height * Channels];
        var tile = new PdfTileTarget(pixels, width, height, width * Channels);
        return width == side && height == side && (image is not null) == embed && renderer.GetEmbeddedThumbnail(-1) is null
            && renderer.RenderThumbnail(0, side, tile) && pixels[0] == (embed ? gray : byte.MaxValue) && pixels[1] == (embed ? gray : 0)
            && !renderer.RenderThumbnail(0, side, default) && !renderer.RenderThumbnail(-1, side, tile);
    });

    /// <summary>Both PNG entry points and stream output agree on the bytes and actual rotated dimensions.</summary>
    /// <param name="cancellationToken">Cancels rendering and PNG writes.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PngHasTheRequestedDimensions(CancellationToken cancellationToken) => Gen.Select(Gen.Int[1, MaxSide], Gen.Bool, Gen.Bool).SampleAsync(async (side, rotate, transparent) =>
    {
        var pdf = new RenderTestPdf(side, side + 1) { Content = "1 0 0 rg 0 0 1 1 re f" };
        using var doc = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        using var renderer = new PdfPageRenderer(doc);
        var options = PdfPngOptions.Default with { Dpi = ScreenDpi, QuarterTurns = rotate ? 1 : 0, Transparent = transparent, Flags = PdfRenderFlags.None };
        var png = SyncPng(renderer, options, cancellationToken);
        var fromAsync = await renderer.RenderPngAsync(0, options, cancellationToken);
        await using var stream = new MemoryStream();
        await renderer.WritePngAsync(0, options, stream, cancellationToken);
        return png.AsSpan().SequenceEqual(fromAsync) && png.AsSpan().SequenceEqual(stream.ToArray())
            && BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(WidthOffset)) == (rotate ? side + 1 : side)
            && BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(WidthOffset + sizeof(int))) == (rotate ? side : side + 1);
    });

    /// <summary>SVG and PostScript exporters write the same page synchronously and asynchronously.</summary>
    /// <param name="cancellationToken">Cancels export.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task VectorExportsAgree(CancellationToken cancellationToken) => Gen.Select(Gen.Int[1, MaxSide], Gen.Bool).SampleAsync(async (side, annotations) =>
    {
        var pdf = new RenderTestPdf(side, side) { Content = Square };
        using var document = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        using var renderer = new PdfPageRenderer(document);
        var flags = annotations ? PdfRenderFlags.Annotations : PdfRenderFlags.None;
        await using var sync = new MemoryStream();
        await using var other = new MemoryStream();
        if (!renderer.WriteSvg(0, flags, sync) || !await renderer.WriteSvgAsync(0, flags, other, cancellationToken)
            || !sync.ToArray().AsSpan().SequenceEqual(other.ToArray()) || sync.Length == 0 || renderer.WriteSvg(-1, flags, sync))
        {
            return false;
        }

        sync.SetLength(0);
        other.SetLength(0);
        var options = annotations ? PdfPostScriptOptions.Eps : PdfPostScriptOptions.Document;
        var report = SyncPostScript(renderer, flags, options, sync, cancellationToken);
        var fromAsync = await renderer.WritePostScriptAsync([0], flags, options, other, cancellationToken);
        return report.PagesWritten == 1 && fromAsync == report && sync.Length > 0 && sync.ToArray().AsSpan().SequenceEqual(other.ToArray());
    });

    /// <summary>Gets the reference image through the synchronous PNG API.</summary>
    /// <param name="renderer">The page renderer.</param>
    /// <param name="options">The PNG settings.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The complete PNG.</returns>
    private static byte[] SyncPng(PdfPageRenderer renderer, PdfPngOptions options, CancellationToken cancellationToken) => renderer.RenderPng(0, options, cancellationToken);

    /// <summary>Writes the reference vector page through the synchronous PostScript API.</summary>
    /// <param name="renderer">The page renderer.</param>
    /// <param name="flags">The drawing flags.</param>
    /// <param name="options">The PostScript options.</param>
    /// <param name="destination">Receives the page.</param>
    /// <param name="cancellationToken">Cancels export.</param>
    /// <returns>The reported page count and approximations.</returns>
    private static PdfPostScriptReport SyncPostScript(PdfPageRenderer renderer, PdfRenderFlags flags, PdfPostScriptOptions options, Stream destination, CancellationToken cancellationToken) =>
        renderer.WritePostScript([0], flags, options, destination, cancellationToken);
}
