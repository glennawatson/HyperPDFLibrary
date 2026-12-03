// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;

namespace HyperPdfLibrary.Rendering;

/// <summary>Draws whole pages straight to PNG files.</summary>
public sealed partial class PdfPageRenderer
{
    /// <summary>The bytes of one premultiplied BGRA pixel.</summary>
    private const int PngPixelBytes = 4;

    /// <summary>Draws a whole page and encodes it as a PNG picture, using the pixel buffer for this call only.</summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="options">The resolution, flags and background.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The PNG file's bytes; the picture is the page size times <see cref="PdfPngOptions.Dpi"/> divided by 72, rounded up.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not a page of the document, or the resolution is not a finite positive number.</exception>
    /// <exception cref="ObjectDisposedException">The renderer or its document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The drawing backend could not draw the page, for example because it cannot leave the page transparent.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public byte[] RenderPng(int pageIndex, PdfPngOptions options, CancellationToken cancellationToken)
    {
        var size = PreparePng(pageIndex, options);
        var pixels = ArrayPool<byte>.Shared.Rent(size.Length);
        try
        {
            var request = new PdfTileRequest(pageIndex, options.Scale, options.QuarterTurns, 0, 0, options.RenderFlags);
            if (!Render(request, new(pixels.AsSpan(0, size.Length), size.Width, size.Height, size.Stride)))
            {
                throw new InvalidOperationException("The drawing backend could not draw the page.");
            }

            return PdfRasterFiles.EncodePremultipliedBgra(pixels.AsSpan(0, size.Length), size.Width, size.Height, size.Stride, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    /// <summary>Loads what the page needs, draws it and encodes it as a PNG picture.</summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="options">The resolution, flags and background.</param>
    /// <param name="cancellationToken">Cancels loading, drawing and encoding.</param>
    /// <returns>The PNG file's bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not a page of the document, or the resolution is not a finite positive number.</exception>
    /// <exception cref="ObjectDisposedException">The renderer or its document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The drawing backend could not draw the page.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public async ValueTask<byte[]> RenderPngAsync(int pageIndex, PdfPngOptions options, CancellationToken cancellationToken)
    {
        var size = PreparePng(pageIndex, options);
        var pixels = ArrayPool<byte>.Shared.Rent(size.Length);
        try
        {
            var request = new PdfTileRequest(pageIndex, options.Scale, options.QuarterTurns, 0, 0, options.RenderFlags);
            if (!await RenderAsync(request, pixels.AsMemory(0, size.Length), size.Width, size.Height, size.Stride, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException("The drawing backend could not draw the page.");
            }

            return PdfRasterFiles.EncodePremultipliedBgra(pixels.AsSpan(0, size.Length), size.Width, size.Height, size.Stride, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    /// <summary>Loads what the page needs, draws it and writes it to a stream as a PNG picture.</summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="options">The resolution, flags and background.</param>
    /// <param name="destination">The stream the PNG file is written to; it stays open.</param>
    /// <param name="cancellationToken">Cancels loading, drawing, encoding and writing.</param>
    /// <returns>A task that completes when the file is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not a page of the document, or the resolution is not a finite positive number.</exception>
    /// <exception cref="ObjectDisposedException">The renderer or its document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The drawing backend could not draw the page.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public async ValueTask WritePngAsync(int pageIndex, PdfPngOptions options, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var png = await RenderPngAsync(pageIndex, options, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(png, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks a PNG request and works out the picture's size.</summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="options">The options.</param>
    /// <returns>The picture's size and buffer length.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page or resolution is not valid.</exception>
    /// <exception cref="ObjectDisposedException">The renderer or its document has been disposed.</exception>
    private PngSize PreparePng(int pageIndex, PdfPngOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ObjectDisposedException.ThrowIf(_disposed || _document.IsDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, _document.PageCount);
        if (!float.IsFinite(options.Dpi) || options.Dpi <= 0F)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Dpi, "The resolution must be a finite positive number.");
        }

        GetPixelSize(PdfDocumentPages.GetPage(_document, pageIndex), options.QuarterTurns, options.Scale, out var width, out var height);
        var stride = checked(width * PngPixelBytes);
        return new(width, height, stride, checked(stride * height));
    }

    /// <summary>The size of a PNG picture and its pixel buffer.</summary>
    /// <param name="Width">The width in pixels.</param>
    /// <param name="Height">The height in pixels.</param>
    /// <param name="Stride">The bytes in one row.</param>
    /// <param name="Length">The bytes in the buffer.</param>
    private readonly record struct PngSize(int Width, int Height, int Stride, int Length);
}
