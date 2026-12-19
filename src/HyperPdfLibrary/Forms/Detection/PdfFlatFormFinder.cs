// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using HyperCodecs.Imaging;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Forms.Detection;

/// <summary>
/// Finds the places to write on a page of a form that has no fields: it renders the page, turns it grey and looks for lines, boxes and
/// rows of boxes. One finder keeps the buffers its detector reuses, so give each thread its own, or share one, since it takes a lock.
/// </summary>
[DebuggerDisplay("PdfFlatFormFinder")]
public sealed class PdfFlatFormFinder
{
    /// <summary>The pixels rendered for each point of the page.</summary>
    private const float ReadScale = 2;

    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The longest side rendered, in pixels.</summary>
    private const int MaxSide = 4096;

    /// <summary>The detector that holds the buffers.</summary>
    private readonly PdfFormRegionDetector _detector = new();

    /// <summary>Keeps two threads from using the detector's buffers together.</summary>
    private readonly Lock _gate = new();

    /// <summary>Finds the places to write on a page, rendering it with a renderer made for the call.</summary>
    /// <param name="document">The document, opened with a drawing backend.</param>
    /// <param name="pageIndex">The zero based page.</param>
    /// <param name="output">Receives the places, top to bottom, in points from the page's top left.</param>
    /// <param name="cancellationToken">Stops the work between the render and the scan.</param>
    public void Find(PdfDocument document, int pageIndex, List<PdfFormRegion> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        using var renderer = new PdfPageRenderer(document);
        Find(document, renderer, pageIndex, output, cancellationToken);
    }

    /// <summary>Finds the places to write on a page.</summary>
    /// <param name="document">The document.</param>
    /// <param name="renderer">Renders the page; it must be a renderer of the same document.</param>
    /// <param name="pageIndex">The zero based page.</param>
    /// <param name="output">Receives the places, top to bottom, in points from the page's top left.</param>
    /// <param name="cancellationToken">Stops the work between the render and the scan.</param>
    public void Find(PdfDocument document, PdfPageRenderer renderer, int pageIndex, List<PdfFormRegion> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        if ((uint)pageIndex >= (uint)document.PageCount)
        {
            return;
        }

        var page = PdfDocumentPages.GetPage(document, pageIndex);
        var scale = Math.Min(ReadScale, MaxSide / Math.Max(page.Width, page.Height));
        PdfPageRenderer.GetPixelSize(page, 0, scale, out var width, out var height);
        var pixels = ArrayPool<byte>.Shared.Rent(width * height * PixelBytes);
        var luma = ArrayPool<byte>.Shared.Rent(width * height);
        try
        {
            var bgra = pixels.AsSpan(0, width * height * PixelBytes);
            bgra.Fill(byte.MaxValue);
            if (!renderer.Render(new(pageIndex, scale, 0, 0, 0, PdfRenderFlags.None), new(bgra, width, height, width * PixelBytes)))
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            ImageLuma.FromBgra(bgra, luma.AsSpan(0, width * height));
            lock (_gate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _detector.Detect(luma.AsSpan(0, width * height), new(width, height, width), scale, output);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(luma);
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }
}
