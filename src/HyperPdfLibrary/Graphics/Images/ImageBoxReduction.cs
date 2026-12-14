// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Graphics.Images;

/// <summary>
/// Reduces a decoded image by a power of two with the HyperCodecs area average: colours are averaged as linear light and
/// weighted by alpha, and stencil coverage is averaged as it is.
/// </summary>
internal static class ImageBoxReduction
{
    /// <summary>The most halvings one reduction applies.</summary>
    internal const int MaxLevels = 8;

    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int BgraChannels = 4;

    /// <summary>Gets the size one dimension has after a reduction.</summary>
    /// <param name="size">The source size.</param>
    /// <param name="levels">The halvings.</param>
    /// <returns>The reduced size, at least one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReducedSize(int size, int levels) => (int)Math.Max(1, ((long)size + (1 << levels) - 1) >> levels);

    /// <summary>Reduces an image by a number of halvings.</summary>
    /// <param name="source">The decoded image: gray, a stencil mask or premultiplied BGRA.</param>
    /// <param name="levels">The halvings, so each output pixel covers a square of <c>2^levels</c> source pixels.</param>
    /// <param name="cancellationToken">Cancels between blocks.</param>
    /// <returns>The reduced image, or <paramref name="source"/> when nothing can be reduced.</returns>
    internal static PdfImageData Reduce(PdfImageData source, int levels, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var channels = source.IsGray || source.IsStencilMask ? 1 : BgraChannels;
        if (levels <= 0 || source.UnsupportedCodec != PdfImageCodec.None || (long)source.Width * source.Height * channels != source.Pixels.Length)
        {
            return source;
        }

        levels = Math.Min(levels, MaxLevels);
        var layout = ImageAreaLayout.PremultipliedBlueGreenRedAlpha8;
        if (channels == 1)
        {
            layout = source.IsStencilMask ? ImageAreaLayout.Coverage8 : ImageAreaLayout.Gray8;
        }

        var size = new ImageSize(source.Width, source.Height);
        var (width, height) = ImageEdits.GetAreaReducedSize(size, levels, layout);
        var pixels = PixelMemory.AllocateUninitialized((long)width * height * channels, out var pinned);
        ImageEdits.ReduceArea(source.Pixels, size, levels, layout, pixels.AsSpan(0, width * height * channels), cancellationToken);
        return new(width, height, pixels, source.IsStencilMask, source.Interpolate, PdfImageCodec.None) { IsGray = source.IsGray, IsPinned = pinned };
    }
}
