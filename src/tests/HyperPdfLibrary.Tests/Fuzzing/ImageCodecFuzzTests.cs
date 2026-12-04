// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Graphics.Images.Jbig2;
using HyperPdfLibrary.Graphics.Images.Jbig2.Encoding;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics.Jpx;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Random images through the CCITT, JBIG2, JPEG 2000 and JPEG codecs, and random or damaged data through their decoders.</summary>
public sealed class ImageCodecFuzzTests
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The largest bilevel image width.</summary>
    private const int MaximumBilevelWidth = 160;

    /// <summary>The largest bilevel image height.</summary>
    private const int MaximumBilevelHeight = 48;

    /// <summary>The largest K for Group 3 two-dimensional coding.</summary>
    private const int MaximumK = 4;

    /// <summary>The largest JPEG 2000 and JPEG image side.</summary>
    private const int MaximumSide = 24;

    /// <summary>The deepest JPEG 2000 sample.</summary>
    private const int MaximumSampleBits = 16;

    /// <summary>The most JPEG 2000 quality layers.</summary>
    private const int MaximumLayers = 3;

    /// <summary>The most JPEG 2000 decomposition levels.</summary>
    private const int MaximumLevels = 5;

    /// <summary>The lowest JPEG quality.</summary>
    private const int LowestQuality = 1;

    /// <summary>The highest JPEG quality.</summary>
    private const int HighestQuality = 100;

    /// <summary>The longest JPEG restart interval tried.</summary>
    private const int MaximumRestartInterval = 4;

    /// <summary>The largest image side the decoder fuzz declares.</summary>
    private const int MaximumDeclaredSide = 64;

    /// <summary>The weight of damaged valid streams against random bytes in the decoder fuzz.</summary>
    private const int DamagedWeight = 3;

    /// <summary>The bytes of a gray pixel.</summary>
    private const int GrayBytes = 1;

    /// <summary>The bytes of an RGB pixel.</summary>
    private const int RgbBytes = 3;

    /// <summary>The bytes of an RGBX pixel.</summary>
    private const int RgbxBytes = 4;

    /// <summary>The bytes of a sample deeper than eight bits.</summary>
    private const int WideBytes = 2;

    /// <summary>The rows from one black stripe to the next.</summary>
    private const int StripePeriod = 2;

    /// <summary>The JPEG pixel formats.</summary>
    private static readonly PdfJpegPixelFormat[] JpegFormats = [PdfJpegPixelFormat.Gray8, PdfJpegPixelFormat.Rgb24, PdfJpegPixelFormat.Rgbx32];

    /// <summary>The JPEG 2000 component counts with a colour space of their own: gray, RGB and CMYK. Other counts need an ICC profile.</summary>
    private static readonly int[] JpxComponents = [1, RgbBytes, RgbxBytes];

    /// <summary>The JPEG 2000 tile sides tried; zero means one tile.</summary>
    private static readonly int[] TileSides = [0, 8, 16];

    /// <summary>The JPEG 2000 code block sides tried.</summary>
    private static readonly int[] CodeBlockSides = [4, 8, 16, 64];

    /// <summary>The JBIG2 modes that keep every pixel.</summary>
    private static readonly Jbig2EncodeMode[] LosslessModes =
    [
        Jbig2EncodeMode.GenericRegion,
        Jbig2EncodeMode.GenericRegionMmr,
        Jbig2EncodeMode.SymbolText,
        Jbig2EncodeMode.SymbolTextRefined,
        Jbig2EncodeMode.Smallest,
    ];

    /// <summary>The filters an image stream may name.</summary>
    private static readonly KnownName[] ImageFilters =
        [KnownName.DCTDecode, KnownName.JPXDecode, KnownName.JBIG2Decode, KnownName.CCITTFaxDecode, KnownName.FlateDecode, KnownName.RunLengthDecode];

    /// <summary>The colour spaces an image stream may name.</summary>
    private static readonly KnownName[] ColorSpaces = [KnownName.DeviceGray, KnownName.DeviceRGB, KnownName.DeviceCMYK];

    /// <summary>The bits per component an image stream may name, including invalid ones.</summary>
    private static readonly int[] DeclaredBits = [0, 1, 2, 4, 8, 16, 3, 32];

    /// <summary>Gets a bilevel image: packed rows, one bit a pixel, with clear padding, as noise, stripes or blocks.</summary>
    private static Gen<BilevelSample> Bilevel { get; } =
        Gen.Select(Gen.Int[1, MaximumBilevelWidth], Gen.Int[1, MaximumBilevelHeight], Gen.Int[0, 2])
            .SelectMany(static ((int Width, int Height, int Shape) size) =>
                Gen.Byte.Array[Stride(size.Width) * size.Height].Select(noise => new BilevelSample(size.Width, size.Height, Shape(noise, size.Width, size.Height, size.Shape))));

    /// <summary>Gets a JPEG 2000 image of any shape and depth, with random samples in range.</summary>
    private static Gen<PdfJpxImage> JpxImage { get; } =
        Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], Gen.OneOf(JpxComponents), Gen.Int[1, MaximumSampleBits])
            .SelectMany(static ((int Width, int Height, int Components, int Bits) shape) =>
                Gen.Int[0, (1 << shape.Bits) - 1].Array[shape.Width * shape.Height * shape.Components]
                    .Select(samples => new PdfJpxImage(shape.Width, shape.Height, shape.Components, shape.Bits, Pack(samples, shape.Bits))));

    /// <summary>Gets JPEG 2000 coding options: layers, levels, tiles, code blocks, progression and markers.</summary>
    private static Gen<PdfJpxOptions> JpxOptions { get; } =
        Gen.Select(
            Gen.Int[1, MaximumLayers],
            Gen.Int[0, MaximumLevels],
            Gen.OneOf(TileSides),
            Gen.OneOf(CodeBlockSides),
            Gen.Enum<PdfJpxProgression>(),
            Gen.Bool,
            Gen.Bool,
            Gen.Bool).Select(static (layers, levels, tile, block, progression, colorTransform, markers, fileFormat) => new PdfJpxOptions
            {
                Layers = layers,
                DecompositionLevels = levels,
                TileWidth = tile,
                TileHeight = tile,
                CodeBlockWidth = block,
                CodeBlockHeight = block,
                Progression = progression,
                ColorTransform = colorTransform,
                StartOfPacketMarkers = markers,
                EndOfPacketHeaderMarkers = markers,
                WriteFileFormat = fileFormat,
            });

    /// <summary>Gets damaged copies of a JBIG2 stream.</summary>
    private static Gen<byte[]> DamagedJbig2 { get; } =
        FuzzInputs.Damaged(Jbig2Encoder.Encode(Stripes(MaximumDeclaredSide, MaximumDeclaredSide), MaximumDeclaredSide, MaximumDeclaredSide).Data);

    /// <summary>Gets damaged copies of a JPEG stream.</summary>
    private static Gen<byte[]> DamagedJpeg { get; } =
        FuzzInputs.Damaged(PdfJpegEncoder.Encode(
            Gradient(MaximumDeclaredSide * MaximumDeclaredSide * RgbBytes),
            PdfJpegPixelFormat.Rgb24,
            MaximumDeclaredSide,
            MaximumDeclaredSide,
            PdfJpegOptions.Default,
            CancellationToken.None));

    /// <summary>Gets damaged copies of a JPEG 2000 stream.</summary>
    private static Gen<byte[]> DamagedJpx { get; } =
        FuzzInputs.Damaged(PdfJpxEncoder.Encode(new(MaximumDeclaredSide, MaximumDeclaredSide, RgbBytes, ByteBits, Gradient(MaximumDeclaredSide * MaximumDeclaredSide * RgbBytes))));

    /// <summary>Gets damaged copies of a Group 4 stream.</summary>
    private static Gen<byte[]> DamagedCcitt { get; } = FuzzInputs.Damaged(EncodeGroup4(Stripes(MaximumDeclaredSide, MaximumDeclaredSide), MaximumDeclaredSide, MaximumDeclaredSide));

    /// <summary>Gets damaged copies of a valid stream from every codec.</summary>
    private static Gen<byte[]> DamagedCodecStreams { get; } = Gen.OneOf(DamagedJbig2, DamagedJpeg, DamagedJpx, DamagedCcitt);

    /// <summary>CCITT coding with any K and any combination of options decodes to the rows it was given.</summary>
    [Test]
    public void CcittRoundTrips() =>
        Gen.Select(Bilevel, Gen.Int[-1, MaximumK], Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (image, k, blackIs1, byteAlign, endOfLine, endOfBlock) =>
        {
            var parameters = new CcittParameters(k, image.Width, 0, blackIs1, byteAlign, k >= 0 && endOfLine, endOfBlock);
            var encoded = default(PooledBuffer);
            try
            {
                CcittEncoder.Encode(image.Rows, image.Width, image.Height, parameters, ref encoded, new(), CancellationToken.None);
                var decoded = new byte[image.Rows.Length];
                CcittFaxDecoder.Decode(encoded.WrittenSpan, parameters with { Rows = image.Height }, image.Width, image.Height, decoded);
                ClearPadding(decoded, image.Width, image.Height);
                return decoded.AsSpan().SequenceEqual(image.Rows);
            }
            finally
            {
                encoded.Dispose();
            }
        });

    /// <summary>Every lossless JBIG2 mode decodes to the rows it was given.</summary>
    [Test]
    public void Jbig2RoundTrips() =>
        Gen.Select(Bilevel, Gen.OneOf(LosslessModes)).Sample(static (image, mode) =>
        {
            var coded = Jbig2Encoder.Encode(image.Rows, image.Width, image.Height, new() { Mode = mode });
            if (!coded.IsLossless)
            {
                return true;
            }

            var decoded = new byte[Jbig2Decoder.GetRowBytes(image.Width) * image.Height];
            if (!Jbig2Decoder.TryDecode(coded.Data, coded.Globals, image.Width, image.Height, decoded))
            {
                return false;
            }

            ClearPadding(decoded, image.Width, image.Height);
            return decoded.AsSpan().SequenceEqual(image.Rows);
        });

    /// <summary>Lossless JPEG 2000 coding with any options decodes to the samples it was given.</summary>
    [Test]
    public void JpxLosslessRoundTrips() =>
        Gen.Select(JpxImage, JpxOptions).Sample(static (image, options) =>
        {
            var planes = JpxDecoderTests.DecodePlanes(PdfJpxEncoder.Encode(image, options with { WriteFileFormat = true }, CancellationToken.None));
            if (planes is null || planes.Length != image.Components)
            {
                return false;
            }

            for (var c = 0; c < planes.Length; c++)
            {
                if (!planes[c].AsSpan().SequenceEqual(JpxEncoderSamples.Component(image, c)))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>JPEG coding with any quality, subsampling, restart interval and progression decodes to an image of the same size.</summary>
    [Test]
    public void JpegEncodesDecodableImages() =>
        Gen.Select(
            Gen.Int[1, MaximumSide],
            Gen.Int[1, MaximumSide],
            Gen.OneOf(JpegFormats),
            Gen.Int[LowestQuality, HighestQuality],
            Gen.Enum<PdfJpegSubsampling>(),
            Gen.Int[0, MaximumRestartInterval],
            Gen.Bool,
            Gen.Bool).SelectMany(static ((int Width, int Height, PdfJpegPixelFormat Format, int Quality, PdfJpegSubsampling Subsampling, int Restart, bool Progressive, bool Optimize) shape) =>
                Gen.Byte.Array[shape.Width * shape.Height * BytesPerPixel(shape.Format)].Select(pixels => (shape, pixels)))
            .Sample(static sample =>
            {
                var (shape, pixels) = sample;
                var options = new PdfJpegOptions
                {
                    Quality = shape.Quality,
                    Subsampling = shape.Subsampling,
                    RestartInterval = shape.Restart,
                    Progressive = shape.Progressive,
                    OptimizeHuffman = shape.Optimize,
                };
                var jpeg = PdfJpegEncoder.Encode(pixels, shape.Format, shape.Width, shape.Height, options, CancellationToken.None);
                var space = shape.Format == PdfJpegPixelFormat.Gray8 ? KnownName.DeviceGray : KnownName.DeviceRGB;
                var image = PdfImageDecoder.DecodeInline(ImageDictionary(KnownName.DCTDecode, shape.Width, shape.Height, ByteBits, space), jpeg, null);
                return image is not null && image.Width == shape.Width && image.Height == shape.Height;
            });

    /// <summary>Random bytes and damaged codec streams, under any declared size, depth and colour space, decode or are refused with a <see cref="PdfException"/>.</summary>
    [Test]
    public void ImageDecodersSurviveAnyInput() =>
        Gen.Select(
            Gen.Frequency((1, FuzzInputs.Bytes), (DamagedWeight, DamagedCodecStreams)),
            Gen.OneOf(ImageFilters),
            Gen.Int[0, MaximumDeclaredSide],
            Gen.Int[0, MaximumDeclaredSide],
            Gen.OneOf(DeclaredBits),
            Gen.OneOf(ColorSpaces)).Sample(static (data, filter, width, height, bits, space) =>
        {
            using var budget = FuzzInputs.Budget();
            var dictionary = ImageDictionary(filter, width, height, bits, space);
            var token = budget.Token;
            FuzzInputs.RunAllowingRejection(() => _ = PdfImageDecoder.DecodeInline(dictionary, data, null, token));
        });

    /// <summary>Random bytes and damaged JBIG2 streams decode or are refused, without throwing.</summary>
    [Test]
    public void Jbig2DecoderSurvivesAnyInput() =>
        Gen.Select(Gen.Frequency((1, FuzzInputs.Bytes), (DamagedWeight, DamagedJbig2)), Gen.Int[1, MaximumDeclaredSide], Gen.Int[1, MaximumDeclaredSide])
            .Sample(static (data, width, height) =>
            {
                using var budget = FuzzInputs.Budget();
                var rows = new byte[Jbig2Decoder.GetRowBytes(width) * height];
                _ = Jbig2Decoder.TryDecode(data, width, height, rows, budget.Token);
            });

    /// <summary>Builds an image dictionary.</summary>
    /// <param name="filter">The /Filter.</param>
    /// <param name="width">The /Width.</param>
    /// <param name="height">The /Height.</param>
    /// <param name="bits">The /BitsPerComponent.</param>
    /// <param name="space">The /ColorSpace.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary ImageDictionary(KnownName filter, int width, int height, int bits, KnownName space)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Add(KnownName.Filter, PdfValue.FromName(filter));
        dictionary.Add(KnownName.Width, PdfValue.FromInteger(width));
        dictionary.Add(KnownName.Height, PdfValue.FromInteger(height));
        dictionary.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(bits));
        dictionary.Add(KnownName.ColorSpace, PdfValue.FromName(space));
        if (filter == KnownName.CCITTFaxDecode)
        {
            var parameters = new PdfDictionary(null);
            parameters.Add(KnownName.K, PdfValue.FromInteger(-1));
            parameters.Add(KnownName.Columns, PdfValue.FromInteger(width));
            parameters.Add(KnownName.Rows, PdfValue.FromInteger(height));
            dictionary.Add(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
        }

        return dictionary;
    }

    /// <summary>Gets the bytes of one pixel in a JPEG pixel format.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The bytes.</returns>
    private static int BytesPerPixel(PdfJpegPixelFormat format) => format switch
    {
        PdfJpegPixelFormat.Gray8 => GrayBytes,
        PdfJpegPixelFormat.Rgb24 => RgbBytes,
        _ => RgbxBytes,
    };

    /// <summary>Gets the bytes in one packed bilevel row.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The row length.</returns>
    private static int Stride(int width) => (width + ByteBits - 1) / ByteBits;

    /// <summary>Packs samples one or two bytes each, big-endian, as <see cref="PdfJpxImage"/> holds them.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="bits">The bits per sample.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Pack(int[] samples, int bits)
    {
        if (bits <= ByteBits)
        {
            return [.. samples.Select(static sample => (byte)sample)];
        }

        var bytes = new byte[samples.Length * WideBytes];
        for (var i = 0; i < samples.Length; i++)
        {
            bytes[i * WideBytes] = (byte)(samples[i] >> ByteBits);
            bytes[(i * WideBytes) + 1] = (byte)samples[i];
        }

        return bytes;
    }

    /// <summary>Turns noise into one of three image shapes: the noise itself, horizontal stripes, or blocks.</summary>
    /// <param name="noise">Random packed rows.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="shape">0 for noise, 1 for stripes, 2 for blocks.</param>
    /// <returns>The rows, with clear padding.</returns>
    private static byte[] Shape(byte[] noise, int width, int height, int shape)
    {
        var stride = (width + ByteBits - 1) / ByteBits;
        if (shape != 0)
        {
            for (var y = 0; y < height; y++)
            {
                var source = shape == 1 ? (y * stride) : ((y / ByteBits) * stride);
                noise.AsSpan(y * stride, stride).Fill(noise[source % noise.Length]);
            }
        }

        ClearPadding(noise, width, height);
        return noise;
    }

    /// <summary>Clears the bits past the last pixel of each row.</summary>
    /// <param name="rows">The packed rows.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    private static void ClearPadding(byte[] rows, int width, int height)
    {
        var stride = (width + ByteBits - 1) / ByteBits;
        var padding = (stride * ByteBits) - width;
        if (padding == 0)
        {
            return;
        }

        var mask = (byte)(byte.MaxValue << padding);
        for (var y = 0; y < height; y++)
        {
            rows[(y * stride) + stride - 1] &= mask;
        }
    }

    /// <summary>Makes stripes of black and white rows.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The packed rows.</returns>
    private static byte[] Stripes(int width, int height)
    {
        var stride = (width + ByteBits - 1) / ByteBits;
        var rows = new byte[stride * height];
        for (var y = 0; y < height; y += StripePeriod)
        {
            rows.AsSpan(y * stride, stride).Fill(byte.MaxValue);
        }

        return rows;
    }

    /// <summary>Makes a ramp of bytes.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Gradient(int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)i;
        }

        return bytes;
    }

    /// <summary>Codes rows as Group 4.</summary>
    /// <param name="rows">The packed rows.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The coded data.</returns>
    private static byte[] EncodeGroup4(byte[] rows, int width, int height)
    {
        var output = default(PooledBuffer);
        try
        {
            CcittEncoder.EncodeGroup4(rows, width, height, false, ref output, new(), CancellationToken.None);
            return output.ToArray();
        }
        finally
        {
            output.Dispose();
        }
    }

    /// <summary>A bilevel image.</summary>
    /// <param name="Width">The width in pixels.</param>
    /// <param name="Height">The height in pixels.</param>
    /// <param name="Rows">The packed rows with clear padding.</param>
    private sealed record BilevelSample(int Width, int Height, byte[] Rows);
}
