// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.TextLayer;

/// <summary>
/// Finds the images on each page that have no usable text, hands each one to the host's text recogniser, keeps the words that
/// are confident and not already on the page, and writes them as an invisible text layer so the page becomes searchable while
/// it looks the same. Regions that already hold text, such as an earlier text layer, are not recognised again. No recognition
/// engine is built in and nothing goes over the network.
/// </summary>
public static class PdfOcrOrchestrator
{
    /// <summary>Half, for centres.</summary>
    private const float Half = 0.5F;

    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>Recognises the image regions of every page.</summary>
    /// <param name="document">The document; its pages gain text layers when <see cref="PdfOcrOptions.WriteTextLayer"/> is set.</param>
    /// <param name="recogniser">The host's text recogniser.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels between regions and inside rendering and recognition.</param>
    /// <returns>A report for each page that has image regions.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="recogniser"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A region needs sizing and <see cref="PdfOcrOptions.MaximumPixels"/> is less than one.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static async ValueTask<IReadOnlyList<PdfOcrPageReport>> RecogniseAsync(PdfDocument document, PdfRegionRecogniser recogniser, PdfOcrOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(recogniser);
        var settings = options ?? PdfOcrOptions.Default;
        var reports = new List<PdfOcrPageReport>();
        for (var i = 0; i < document.PageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await RecognisePageAsync(document, i, recogniser, settings, cancellationToken).ConfigureAwait(false) is { } report)
            {
                reports.Add(report);
            }
        }

        return reports;
    }

    /// <summary>Finds a page's image regions and splits them into those to recognise and those that already hold text.</summary>
    /// <param name="content">The page's marked content.</param>
    /// <param name="options">The options.</param>
    /// <param name="regions">Receives the regions to recognise.</param>
    /// <param name="withText">Receives the regions that already hold text.</param>
    internal static void FindRegions(PdfMarkedContentPage content, PdfOcrOptions options, List<PdfViewerRect> regions, List<PdfViewerRect> withText)
    {
        foreach (var drawn in content.Images)
        {
            var image = drawn.Bounds;
            var clipped = new PdfViewerRect(Math.Max(image.Left, 0F), Math.Max(image.Top, 0F), Math.Min(image.Right, content.Width), Math.Min(image.Bottom, content.Height));
            if (clipped.Width < options.SmallestSide || clipped.Height < options.SmallestSide)
            {
                continue;
            }

            (CountGlyphs(content, clipped) > options.ExistingGlyphLimit ? withText : regions).Add(clipped);
        }
    }

    /// <summary>Recognises one page.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="recogniser">The recogniser.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels recognition.</param>
    /// <returns>The report, or <see langword="null"/> for a page without image regions.</returns>
    private static async ValueTask<PdfOcrPageReport?> RecognisePageAsync(
        PdfDocument document,
        int pageIndex,
        PdfRegionRecogniser recogniser,
        PdfOcrOptions options,
        CancellationToken cancellationToken)
    {
        var content = PdfDocumentTagged.GetMarkedContent(document, pageIndex);
        var regions = new List<PdfViewerRect>();
        var withText = new List<PdfViewerRect>();
        FindRegions(content, options, regions, withText);
        if (regions.Count == 0 && withText.Count == 0)
        {
            return null;
        }

        var sorted = new PageWords(content, options.MinimumConfidence);
        foreach (var bounds in regions)
        {
            var region = await RenderAsync(pageIndex, bounds, options, cancellationToken).ConfigureAwait(false);
            if (await recogniser(region, cancellationToken).ConfigureAwait(false) is { } words)
            {
                sorted.Add(region, words);
            }
        }

        var written = options.WriteTextLayer ? Write(document, pageIndex, sorted.Kept) : 0;
        return new(pageIndex, regions, withText, sorted.Kept, sorted.LowConfidence, sorted.Duplicates, written);
    }

    /// <summary>Renders a region for the recogniser, at a scale that keeps it within the pixel limit.</summary>
    /// <param name="pageIndex">The page.</param>
    /// <param name="bounds">The region.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels drawing the region.</param>
    /// <returns>The region's geometry and pixels.</returns>
    private static async ValueTask<PdfOcrRegion> RenderAsync(int pageIndex, PdfViewerRect bounds, PdfOcrOptions options, CancellationToken cancellationToken)
    {
        var scale = FitScale(bounds, options);
        var width = Math.Max((int)MathF.Ceiling(bounds.Width * scale), 1);
        var height = Math.Max((int)MathF.Ceiling(bounds.Height * scale), 1);
        if (options.Renderer is not { } renderer)
        {
            return new(pageIndex, bounds, scale, width, height, ReadOnlyMemory<byte>.Empty);
        }

        var pixels = new byte[width * height * BytesPerPixel];
        var request = new PdfTileRequest(pageIndex, scale, 0, (int)MathF.Floor(bounds.Left * scale), (int)MathF.Floor(bounds.Top * scale), PdfRenderFlags.None);
        var drawn = await renderer.RenderAsync(request, pixels, width, height, width * BytesPerPixel, cancellationToken).ConfigureAwait(false);
        return new(pageIndex, bounds, scale, width, height, drawn ? pixels : ReadOnlyMemory<byte>.Empty);
    }

    /// <summary>Chooses the greatest requested scale whose whole-pixel tile fits the budget.</summary>
    /// <param name="bounds">The visible region in page points.</param>
    /// <param name="options">The requested scale and pixel limit.</param>
    /// <returns>The scale used for both the tile and the recogniser's coordinates.</returns>
    private static float FitScale(PdfViewerRect bounds, PdfOcrOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaximumPixels, 1L);
        var limit = options.Renderer is null ? options.MaximumPixels : Math.Min(options.MaximumPixels, Array.MaxLength / BytesPerPixel);
        var scale = options.Scale;
        if (FitsTile(bounds, scale, limit))
        {
            return scale;
        }

        // Positive floats have the same ordering as their bit patterns. Search for the last
        // scale that fits after rounding each side up, including tiles only one pixel wide.
        var low = 0;
        var high = BitConverter.SingleToInt32Bits(scale);
        while (high - low > 1)
        {
            var middle = low + ((high - low) >> 1);
            if (FitsTile(bounds, BitConverter.Int32BitsToSingle(middle), limit))
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return BitConverter.Int32BitsToSingle(low);
    }

    /// <summary>Checks the integer dimensions and the total number of pixels after rounding.</summary>
    /// <param name="bounds">The region in page points.</param>
    /// <param name="scale">The pixels per point.</param>
    /// <param name="limit">The permitted number of pixels.</param>
    /// <returns>Whether the region fits.</returns>
    private static bool FitsTile(PdfViewerRect bounds, float scale, long limit)
    {
        var width = Math.Max(1D, MathF.Ceiling(bounds.Width * scale));
        var height = Math.Max(1D, MathF.Ceiling(bounds.Height * scale));
        return width <= int.MaxValue && height <= int.MaxValue && (long)width * (long)height <= limit;
    }

    /// <summary>Writes words to a page as an invisible text layer.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="words">The words, on the page as shown.</param>
    /// <returns>The number of words written.</returns>
    private static int Write(PdfDocument document, int pageIndex, List<PdfOcrWord> words)
    {
        if (words.Count == 0)
        {
            return 0;
        }

        IPdfTextLayerFont[] fonts = [new PdfStandardTextLayerFont(document.Objects, AppearanceFont.Helvetica)];
        var layer = new PdfTextLayerWord[words.Count];
        for (var w = 0; w < words.Count; w++)
        {
            var bounds = words[w].Bounds;
            layer[w] = new(words[w].Text, bounds.Left, bounds.Top, bounds.Right, bounds.Bottom, 0);
        }

        var written = PdfTextLayer.Append(document.Objects, PdfDocumentPages.GetPage(document, pageIndex), layer, fonts);
        if (written > 0)
        {
            PdfDocumentOptimizing.RefreshAfterOptimizerEdit(document);
        }

        return written;
    }

    /// <summary>Counts the glyphs whose centre is inside a region.</summary>
    /// <param name="content">The page's marked content.</param>
    /// <param name="region">The region.</param>
    /// <returns>The count.</returns>
    private static int CountGlyphs(PdfMarkedContentPage content, PdfViewerRect region)
    {
        var count = 0;
        foreach (var glyph in content.Glyphs)
        {
            var x = (glyph.Bounds.Left + glyph.Bounds.Right) * Half;
            var y = (glyph.Bounds.Top + glyph.Bounds.Bottom) * Half;
            count += x >= region.Left && x <= region.Right && y >= region.Top && y <= region.Bottom ? 1 : 0;
        }

        return count;
    }
}
