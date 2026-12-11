// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperPdfLibrary.Optimizing;

/// <summary>Codes a black-and-white image as JBIG2 for the optimiser: lossless always, lossy symbol merging only when asked for.</summary>
internal static class BilevelJbig2
{
    /// <summary>The pixels a glyph may differ by before lossy coding stops sharing a symbol bitmap with it.</summary>
    internal const int LossyPixelsPerSymbol = 2;

    /// <summary>Finds the smallest JBIG2 coding of 1-bit rows that is smaller than a limit.</summary>
    /// <param name="rows">The packed rows, in the layout of a PDF image's samples; read in place, not copied.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="mode">Whether lossy symbol merging may be tried.</param>
    /// <param name="limit">The size to beat, in bytes.</param>
    /// <param name="cancellationToken">Cancels the encode.</param>
    /// <returns>The coding, or <see langword="null"/> when none is smaller than the limit.</returns>
    internal static Jbig2Coding? Choose(ReadOnlyMemory<byte> rows, int width, int height, PdfJbig2Mode mode, long limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (limit <= 0)
        {
            return null;
        }

        var size = new ImageSize(width, height);
        var pixels = rows[..size.BilevelByteCount];
        var best = EncodeLossless(pixels, size, cancellationToken);
        if (mode == PdfJbig2Mode.Lossy && EncodeLossy(pixels, size, cancellationToken) is { } lossy && lossy.Length < best.Length)
        {
            return lossy.Length < limit ? new(lossy, false) : null;
        }

        return best.Length < limit ? new(best, true) : null;
    }

    /// <summary>Codes one image losslessly as the smallest of MMR, arithmetic and symbol coding.</summary>
    /// <param name="pixels">The packed samples.</param>
    /// <param name="size">The image size.</param>
    /// <param name="cancellationToken">Cancels the encode.</param>
    /// <returns>The stream's bytes, with any symbol dictionary segments in front of the page's own.</returns>
    private static byte[] EncodeLossless(ReadOnlyMemory<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        var page = new ArrayBufferWriter<byte>();
        var globals = new ArrayBufferWriter<byte>();
        _ = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(pixels, size, page)], globals, cancellationToken);
        return Join(globals, page);
    }

    /// <summary>Codes one image with lossy symbol merging.</summary>
    /// <param name="pixels">The packed samples.</param>
    /// <param name="size">The image size.</param>
    /// <param name="cancellationToken">Cancels the encode.</param>
    /// <returns>The stream's bytes, or <see langword="null"/> when no symbol was actually merged.</returns>
    private static byte[]? EncodeLossy(ReadOnlyMemory<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        var page = new ArrayBufferWriter<byte>();
        var globals = new ArrayBufferWriter<byte>();
        var coding = Jbig2Images.EncodeApproximateEmbeddedBilevel([new(pixels, size, page)], globals, LossyPixelsPerSymbol, cancellationToken);
        return coding == Jbig2BilevelEncoding.SharedLossy ? Join(globals, page) : null;
    }

    /// <summary>
    /// Puts the shared segments in front of the page's segments. A JBIG2Decode stream may hold segments that belong to no
    /// page, so one image needs no separate /JBIG2Globals stream.
    /// </summary>
    /// <param name="globals">The shared segments.</param>
    /// <param name="page">The page segments.</param>
    /// <returns>The joined stream bytes.</returns>
    private static byte[] Join(ArrayBufferWriter<byte> globals, ArrayBufferWriter<byte> page)
    {
        var joined = new byte[globals.WrittenCount + page.WrittenCount];
        globals.WrittenSpan.CopyTo(joined);
        page.WrittenSpan.CopyTo(joined.AsSpan(globals.WrittenCount));
        return joined;
    }

    /// <summary>A JBIG2 coding of one image.</summary>
    /// <param name="Data">The JBIG2Decode stream bytes.</param>
    /// <param name="IsLossless">Whether every pixel is kept.</param>
    internal sealed record Jbig2Coding(byte[] Data, bool IsLossless);
}
