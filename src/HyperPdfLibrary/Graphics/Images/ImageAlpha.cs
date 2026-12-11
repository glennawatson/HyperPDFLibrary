// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Graphics.Images;

/// <summary>Builds and applies alpha planes: stencil coverage, nearest-neighbour resampling and premultiplication.</summary>
internal static class ImageAlpha
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The pixels tested together for being fully opaque.</summary>
    private const int OpaqueBlock = 64;

    /// <summary>The entries in a stencil expansion table: one for each source byte.</summary>
    private const int StencilTableSize = 256;

    /// <summary>The bias that makes the divide by 255 round to nearest.</summary>
    private const int RoundingBias = 128;

    /// <summary>Two, which doubles an index to work in half pixels.</summary>
    private const int PairFactor = 2;

    /// <summary>The index of the alpha byte in a BGRA pixel.</summary>
    private const int AlphaIndex = 3;

    /// <summary>Expands a source byte to eight coverage bytes where 1 bits paint.</summary>
    private static readonly ulong[] StencilOnes = BuildStencilTable(true);

    /// <summary>Expands a source byte to eight coverage bytes where 0 bits paint.</summary>
    private static readonly ulong[] StencilZeros = BuildStencilTable(false);

    /// <summary>Expands one row of 1-bit stencil samples to coverage bytes.</summary>
    /// <param name="row">The packed row.</param>
    /// <param name="coverage">Receives 255 where the mask paints and 0 elsewhere.</param>
    /// <param name="paintOnes">Whether 1 bits paint (an inverted /Decode); otherwise 0 bits paint.</param>
    internal static void ExpandStencilRow(ReadOnlySpan<byte> row, Span<byte> coverage, bool paintOnes)
    {
        // Eight coverage bytes per source byte come from one table read, with the table chosen by which bit value paints.
        var table = paintOnes ? StencilOnes : StencilZeros;
        var whole = coverage.Length / ByteBits;
        for (var i = 0; i < whole; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(coverage.Slice(i * ByteBits, ByteBits), table[row[i]]);
        }

        var rest = coverage.Length - (whole * ByteBits);
        if (rest == 0)
        {
            return;
        }

        Span<byte> last = stackalloc byte[ByteBits];
        BinaryPrimitives.WriteUInt64LittleEndian(last, table[row[whole]]);
        last[..rest].CopyTo(coverage[(whole * ByteBits)..]);
    }

    /// <summary>Builds the table that expands a source byte to eight coverage bytes, the first pixel in the lowest byte.</summary>
    /// <param name="paintOnes">Whether 1 bits paint.</param>
    /// <returns>The 256 entries.</returns>
    internal static ulong[] BuildStencilTable(bool paintOnes)
    {
        var table = new ulong[StencilTableSize];
        for (var value = 0; value < table.Length; value++)
        {
            ulong entry = 0;
            for (var bit = 0; bit < ByteBits; bit++)
            {
                var set = ((value >> (ByteBits - 1 - bit)) & 1) == 1;
                if (set == paintOnes)
                {
                    entry |= (ulong)PixelConverter.MaxByte << (bit * ByteBits);
                }
            }

            table[value] = entry;
        }

        return table;
    }

    /// <summary>
    /// Resamples a grey plane to another size with HyperCodecs: an axis that shrinks averages whole boxes and then
    /// interpolates, and an axis that grows interpolates bilinearly, as the image it masks does.
    /// </summary>
    /// <param name="source">The source plane.</param>
    /// <param name="sourceWidth">The source width.</param>
    /// <param name="sourceHeight">The source height.</param>
    /// <param name="target">Receives the resampled plane.</param>
    /// <param name="width">The target width.</param>
    /// <param name="height">The target height.</param>
    /// <param name="cancellationToken">Cancels resampling.</param>
    internal static void ResamplePlane(ReadOnlySpan<byte> source, int sourceWidth, int sourceHeight, Span<byte> target, int width, int height, CancellationToken cancellationToken)
    {
        var from = new ImageSize(sourceWidth, sourceHeight);
        var to = new ImageSize(width, height);
        var pixels = source[..(sourceWidth * sourceHeight)];
        var destination = target[..(width * height)];
        if (from == to)
        {
            pixels.CopyTo(destination);
            return;
        }

        // Shrinking first keeps every source pixel in the average; growing then fills in the other axis.
        var shrunk = new ImageSize(Math.Min(width, sourceWidth), Math.Min(height, sourceHeight));
        if (shrunk == to)
        {
            ImageEdits.Downsample(pixels, from, to, ImageResampleLayout.Gray8, destination, cancellationToken);
            return;
        }

        if (shrunk == from)
        {
            ImageEdits.ResizeBilinear(pixels, from, to, ImageResampleLayout.Gray8, destination, cancellationToken);
            return;
        }

        var middle = ArrayPool<byte>.Shared.Rent(shrunk.Width * shrunk.Height);
        try
        {
            var reduced = middle.AsSpan(0, shrunk.Width * shrunk.Height);
            ImageEdits.Downsample(pixels, from, shrunk, ImageResampleLayout.Gray8, reduced, cancellationToken);
            ImageEdits.ResizeBilinear(reduced, shrunk, to, ImageResampleLayout.Gray8, destination, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(middle);
        }
    }

    /// <summary>
    /// Replaces colours that were blended with a matte colour by the soft mask: c = m + (c' - m) * 255 / alpha (ISO 32000-1
    /// section 11.6.5.3, the Matte entry). Pixels with zero or full alpha are left alone.
    /// </summary>
    /// <param name="bgra">The opaque, pre-blended pixels.</param>
    /// <param name="alpha">One alpha byte per pixel.</param>
    /// <param name="matte">The matte colour.</param>
    internal static void RemoveMatte(Span<byte> bgra, ReadOnlySpan<byte> alpha, MatteColor matte)
    {
        for (var p = 0; p < alpha.Length; p++)
        {
            var a = alpha[p];
            if (a is 0 or PixelConverter.MaxByte)
            {
                continue;
            }

            var pixel = bgra.Slice(p * PixelConverter.BytesPerPixel, PixelConverter.BytesPerPixel);
            pixel[0] = Unblend(pixel[0], matte.Blue, a);
            pixel[1] = Unblend(pixel[1], matte.Green, a);
            pixel[AlphaIndex - 1] = Unblend(pixel[AlphaIndex - 1], matte.Red, a);
        }
    }

    /// <summary>Multiplies premultiplied BGRA pixels by an alpha plane.</summary>
    /// <param name="bgra">The pixels.</param>
    /// <param name="alpha">One alpha byte per pixel.</param>
    internal static void Multiply(Span<byte> bgra, ReadOnlySpan<byte> alpha)
    {
        // Masks are mostly opaque, so a block of pixels whose alpha is all 255 is skipped with one vectorised test.
        for (var start = 0; start < alpha.Length; start += OpaqueBlock)
        {
            var block = alpha.Slice(start, Math.Min(OpaqueBlock, alpha.Length - start));
            if (block.IndexOfAnyExcept((byte)PixelConverter.MaxByte) >= 0)
            {
                MultiplyBlock(bgra, block, start);
            }
        }
    }

    /// <summary>Multiplies the pixels of one block by their alpha.</summary>
    /// <param name="bgra">The pixels of the whole image.</param>
    /// <param name="block">The alpha of the block.</param>
    /// <param name="start">The index of the block's first pixel.</param>
    internal static void MultiplyBlock(Span<byte> bgra, ReadOnlySpan<byte> block, int start)
    {
        for (var p = 0; p < block.Length; p++)
        {
            var factor = block[p];
            if (factor == PixelConverter.MaxByte)
            {
                continue;
            }

            var pixel = bgra.Slice((start + p) * PixelConverter.BytesPerPixel, PixelConverter.BytesPerPixel);
            if (factor == 0)
            {
                pixel.Clear();
                continue;
            }

            for (var i = 0; i <= AlphaIndex; i++)
            {
                pixel[i] = (byte)Divide255(pixel[i] * factor);
            }
        }
    }

    /// <summary>Recovers a colour channel blended with a matte: m + (c - m) * 255 / alpha, clamped to a byte.</summary>
    /// <param name="blended">The blended channel.</param>
    /// <param name="matte">The matte channel.</param>
    /// <param name="alpha">The alpha, from 1 to 254.</param>
    /// <returns>The recovered channel.</returns>
    private static byte Unblend(byte blended, byte matte, byte alpha) =>
        (byte)Math.Clamp(matte + (((blended - matte) * PixelConverter.MaxByte) / alpha), 0, PixelConverter.MaxByte);

    /// <summary>Divides by 255, rounding to nearest, for products of two bytes.</summary>
    /// <param name="value">The product.</param>
    /// <returns>The quotient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Divide255(int value)
    {
        var biased = value + RoundingBias;
        return (biased + (biased >> ByteBits)) >> ByteBits;
    }
}
