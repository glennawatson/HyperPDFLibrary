// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Numerics;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperPdfLibrary.Creation;

/// <summary>Chooses JPEG 2000 coding for an image and writes the JP2 file a <c>JPXDecode</c> stream holds.</summary>
internal static class Jpeg2000Settings
{
    /// <summary>The highest quality, which gives the finest quantization step.</summary>
    private const int MaxQuality = 100;

    /// <summary>The quality points that halve the quantization step.</summary>
    private const float QualityPerOctave = 16;

    /// <summary>The 8-bit quantization step just below the highest quality.</summary>
    private const float BaseStep = 2;

    /// <summary>The 8-bit quantization step of the highest quality.</summary>
    private const float FinestStep = 1;

    /// <summary>The largest image side that stays one tile.</summary>
    private const int SingleTileSide = 3072;

    /// <summary>The tile side of a larger image.</summary>
    private const int LargeTileSide = 2048;

    /// <summary>The most decomposition levels chosen.</summary>
    private const int MaxLevels = 5;

    /// <summary>The levels kept below the base-2 logarithm of the smallest tile side, so the lowest band keeps a few samples.</summary>
    private const int LevelsBelowSmallestSide = 2;

    /// <summary>The bits of a sample.</summary>
    private const int SampleBits = 8;

    /// <summary>The channels the colour transform works on.</summary>
    private const int TransformChannels = 3;

    /// <summary>
    /// Chooses the coding of an image: one tile up to <see cref="SingleTileSide"/> samples a side, otherwise 2048 sample
    /// tiles; up to five decomposition levels; and for a lossy file a step that halves every 16 quality points.
    /// </summary>
    /// <param name="size">The image size.</param>
    /// <param name="lossy">Whether the file may lose detail; otherwise it is reversible.</param>
    /// <param name="quality">The quality of a lossy file, from 1 to 100.</param>
    /// <returns>The coding options.</returns>
    internal static Jpeg2000EncodingOptions For(ImageSize size, bool lossy, int quality)
    {
        var tileWidth = size.Width <= SingleTileSide ? size.Width : LargeTileSide;
        var tileHeight = size.Height <= SingleTileSide ? size.Height : LargeTileSide;
        var levels = Math.Clamp(BitOperations.Log2((uint)Math.Min(tileWidth, tileHeight)) - LevelsBelowSmallestSide, 0, MaxLevels);
        return Jpeg2000EncodingOptions.Default with
        {
            DecompositionLevels = levels,
            TileSize = new(tileWidth, tileHeight),
            QuantizationStep = lossy ? StepFor(quality) : 0,
            ColorTransform = true,
        };
    }

    /// <summary>Encodes 8-bit grey or RGB samples as a JP2 file whose colour box follows the channel count. JP2 has no CMYK colour space.</summary>
    /// <param name="samples">The samples, interleaved by pixel.</param>
    /// <param name="size">The image size.</param>
    /// <param name="components">The channels of a pixel.</param>
    /// <param name="options">The coding.</param>
    /// <param name="destination">Receives the file.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal static void EncodeJp2(ReadOnlySpan<byte> samples, ImageSize size, int components, Jpeg2000EncodingOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var layout = new Jpeg2000PackedLayout(size, components, SampleBits);

        // The colour transform needs three channels; a grey image cannot use it.
        options = options with { ColorTransform = options.ColorTransform && components == TransformChannels };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Automatic, Jpeg2000AlphaAssociation.None, ReadOnlyMemory<byte>.Empty);
        Jpeg2000Encoder.EncodePackedJp2(samples, in layout, in options, in file, destination, cancellationToken);
    }

    /// <summary>Converts a quality to an 8-bit quantization step.</summary>
    /// <param name="quality">The quality, from 1 to 100.</param>
    /// <returns>The step.</returns>
    private static float StepFor(int quality)
    {
        var clamped = Math.Clamp(quality, 1, MaxQuality);
        return clamped == MaxQuality ? FinestStep : BaseStep * float.Exp2((MaxQuality - clamped) / QualityPerOctave);
    }
}
