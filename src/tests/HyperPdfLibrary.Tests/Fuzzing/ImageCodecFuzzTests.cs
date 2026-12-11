// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Tests.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Random images through the seams between the PDF image code and the HyperCodecs codecs: the filter parameters the PDF
/// side reads and writes, the streams the writers and the optimizer make, and random or damaged data through the decoders.
/// </summary>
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
    private const int MaximumSide = 40;

    /// <summary>The most JPEG 2000 decomposition levels tried.</summary>
    private const int MaximumLevels = 5;

    /// <summary>The lowest JPEG quality.</summary>
    private const int LowestQuality = 1;

    /// <summary>The highest JPEG quality.</summary>
    private const int HighestQuality = 100;

    /// <summary>The largest image side the decoder fuzz declares.</summary>
    private const int MaximumDeclaredSide = 64;

    /// <summary>The weight of damaged valid streams against random bytes in the decoder fuzz.</summary>
    private const int DamagedWeight = 3;

    /// <summary>The bytes of an RGB pixel.</summary>
    private const int RgbBytes = 3;

    /// <summary>The rows from one black stripe to the next.</summary>
    private const int StripePeriod = 2;

    /// <summary>The JPEG 2000 tile sides tried, including one smaller than most images.</summary>
    private static readonly int[] TileSides = [8, 16, 64, 256];

    /// <summary>The filters an image stream may name.</summary>
    private static readonly KnownName[] ImageFilters =
        [KnownName.DCTDecode, KnownName.JPXDecode, KnownName.JBIG2Decode, KnownName.CCITTFaxDecode, KnownName.FlateDecode, KnownName.RunLengthDecode];

    /// <summary>The colour spaces an image stream may name.</summary>
    private static readonly KnownName[] ColorSpaces = [KnownName.DeviceGray, KnownName.DeviceRGB, KnownName.DeviceCMYK];

    /// <summary>The bits per component an image stream may name, including invalid ones.</summary>
    private static readonly int[] DeclaredBits = [0, 1, 2, 4, 8, 16, 3, 32];

    /// <summary>The side of the damaged fixtures.</summary>
    private static readonly ImageSize FixtureSize = new(MaximumDeclaredSide, MaximumDeclaredSide);

    /// <summary>Gets a bilevel image: packed rows, one bit a pixel, with clear padding, as noise, stripes or blocks.</summary>
    private static Gen<BilevelSample> Bilevel { get; } =
        Gen.Select(Gen.Int[1, MaximumBilevelWidth], Gen.Int[1, MaximumBilevelHeight], Gen.Int[0, 2])
            .SelectMany(static ((int Width, int Height, int Shape) size) =>
                Gen.Byte.Array[Stride(size.Width) * size.Height].Select(noise => new BilevelSample(size.Width, size.Height, Shape(noise, size.Width, size.Height, size.Shape))));

    /// <summary>Gets an 8-bit grey or RGB image of any size, with random samples.</summary>
    private static Gen<ColorSample> Color { get; } =
        Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], Gen.OneOf(1, RgbBytes))
            .SelectMany(static ((int Width, int Height, int Components) shape) =>
                Gen.Byte.Array[shape.Width * shape.Height * shape.Components].Select(samples => new ColorSample(shape.Width, shape.Height, shape.Components, samples)));

    /// <summary>Gets damaged copies of a valid stream from every codec.</summary>
    private static Gen<byte[]> DamagedCodecStreams { get; } = Gen.OneOf(
        FuzzInputs.Damaged(CodecTestImages.Jbig2(Stripes(FixtureSize), FixtureSize, CancellationToken.None)),
        FuzzInputs.Damaged(CodecTestImages.Jpeg(CodecTestImages.Gradient(FixtureSize, RgbBytes), FixtureSize, RgbBytes, CancellationToken.None)),
        FuzzInputs.Damaged(CodecTestImages.Jpeg2000(CodecTestImages.Gradient(FixtureSize, RgbBytes), FixtureSize, RgbBytes, false, CancellationToken.None)),
        FuzzInputs.Damaged(CodecTestImages.Fax(Stripes(FixtureSize), FixtureSize, CancellationToken.None)));

    /// <summary>
    /// Verifies that fax data written with any K, byte alignment, end-of-line, end-of-block and BlackIs1 setting, and
    /// described by the matching <c>/DecodeParms</c>, decodes to the same pixels as the rows stored unfiltered.
    /// </summary>
    [Test]
    public void FaxDecodeParmsMatchUnfilteredRows() =>
        Gen.Select(Bilevel, Gen.Int[-1, MaximumK], Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (image, k, blackIs1, byteAlign, endOfLine, endOfBlock) =>
        {
            var size = new ImageSize(image.Width, image.Height);
            var options = new CcittPdfFaxOptions(size, k, endOfLine, byteAlign, endOfBlock, blackIs1);
            var fax = new ArrayBufferWriter<byte>();
            CcittFax.EncodePdf(image.Rows, options, fax, CancellationToken.None);

            var parameters = new PdfDictionary(null);
            parameters.Add(KnownName.K, PdfValue.FromInteger(k));
            parameters.Add(KnownName.Columns, PdfValue.FromInteger(image.Width));
            parameters.Add(KnownName.Rows, PdfValue.FromInteger(image.Height));
            parameters.Add(KnownName.BlackIs1, PdfValue.FromBoolean(blackIs1));
            parameters.Add(KnownName.EncodedByteAlign, PdfValue.FromBoolean(byteAlign));
            parameters.Add(KnownName.EndOfLine, PdfValue.FromBoolean(endOfLine));
            parameters.Add(KnownName.EndOfBlock, PdfValue.FromBoolean(endOfBlock));
            var filtered = ImageDictionary(KnownName.CCITTFaxDecode, image.Width, image.Height, 1, KnownName.DeviceGray);
            filtered.Add(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));

            return SamePixels(
                PdfImageDecoder.DecodeInline(filtered, fax.WrittenSpan, null),
                PdfImageDecoder.DecodeInline(ImageDictionary(null, image.Width, image.Height, 1, KnownName.DeviceGray), image.Rows, null));
        });

    /// <summary>Verifies that the optimizer's lossless JBIG2 coding, globals joined before the page, decodes to the same pixels as the rows stored unfiltered.</summary>
    [Test]
    public void LosslessJbig2MatchesUnfilteredRows() =>
        Bilevel.Sample(static image =>
        {
            var coding = BilevelJbig2.Choose(image.Rows, image.Width, image.Height, PdfJbig2Mode.Lossless, long.MaxValue, CancellationToken.None);
            if (coding is null || !coding.IsLossless)
            {
                return false;
            }

            return SamePixels(
                PdfImageDecoder.DecodeInline(ImageDictionary(KnownName.JBIG2Decode, image.Width, image.Height, 1, KnownName.DeviceGray), coding.Data, null),
                PdfImageDecoder.DecodeInline(ImageDictionary(null, image.Width, image.Height, 1, KnownName.DeviceGray), image.Rows, null));
        });

    /// <summary>
    /// Verifies that a grey or RGB raster written as lossless JPEG 2000, with any decomposition levels and tile size,
    /// decodes to the same pixels as the samples stored unfiltered.
    /// </summary>
    [Test]
    public void LosslessJpeg2000RasterMatchesUnfilteredSamples() =>
        Gen.Select(Color, Gen.Int[0, MaximumLevels], Gen.OneOf(TileSides)).Sample(static (image, levels, tile) =>
        {
            var sink = new ListSink();
            var coding = Jpeg2000EncodingOptions.Default with { DecompositionLevels = levels, TileSize = new(tile, tile) };
            var format = image.Components == 1 ? PdfRasterFormat.Gray8 : PdfRasterFormat.Rgb24;
            var created = PdfImageWriter.AddRaster(sink, new(format, image.Width, image.Height, image.Samples), new PdfImageOptions { Jpeg2000 = coding }, CancellationToken.None);
            var space = image.Components == 1 ? KnownName.DeviceGray : KnownName.DeviceRGB;
            return SamePixels(
                PdfImageDecoder.Decode(sink.GetStream(created.Id)),
                PdfImageDecoder.DecodeInline(ImageDictionary(null, image.Width, image.Height, ByteBits, space), image.Samples, null));
        });

    /// <summary>Verifies that a grey or RGB raster written as JPEG with any quality, subsampling and progression decodes to an image of the same size.</summary>
    [Test]
    public void JpegRasterDecodesAtItsSize() =>
        Gen.Select(Color, Gen.Int[LowestQuality, HighestQuality], Gen.Enum<JpegChromaSubsampling>(), Gen.Bool, Gen.Bool).Sample(static (image, quality, subsampling, progressive, optimize) =>
        {
            var sink = new ListSink();
            var format = image.Components == 1 ? PdfRasterFormat.Gray8 : PdfRasterFormat.Rgb24;
            var jpeg = new JpegEncodingOptions(quality, 0) { Progressive = progressive, OptimizeHuffman = optimize };
            var created = PdfImageWriter.AddRasterAsJpeg(sink, new(format, image.Width, image.Height, image.Samples), jpeg, subsampling, PdfImageOptions.Default, CancellationToken.None);
            var decoded = PdfImageDecoder.Decode(sink.GetStream(created.Id));
            return decoded is not null && decoded.Width == image.Width && decoded.Height == image.Height;
        });

    /// <summary>Verifies that random bytes and damaged codec streams, under any declared size, depth and colour space, decode or are refused with a <see cref="PdfException"/>.</summary>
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
            if (filter == KnownName.CCITTFaxDecode)
            {
                var parameters = new PdfDictionary(null);
                parameters.Add(KnownName.K, PdfValue.FromInteger(-1));
                parameters.Add(KnownName.Columns, PdfValue.FromInteger(width));
                parameters.Add(KnownName.Rows, PdfValue.FromInteger(height));
                dictionary.Add(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
            }

            var token = budget.Token;
            FuzzInputs.RunAllowingRejection(() => _ = PdfImageDecoder.DecodeInline(dictionary, data, null, token));
        });

    /// <summary>Determines whether two decoded images have the same size and pixels.</summary>
    /// <param name="first">The first image.</param>
    /// <param name="second">The second image.</param>
    /// <returns><see langword="true"/> when both decoded and match.</returns>
    private static bool SamePixels(PdfImageData? first, PdfImageData? second) =>
        first is not null
        && second is not null
        && first.Width == second.Width
        && first.Height == second.Height
        && first.IsGray == second.IsGray
        && first.Pixels.AsSpan().SequenceEqual(second.Pixels);

    /// <summary>Builds an image dictionary.</summary>
    /// <param name="filter">The /Filter, or <see langword="null"/> for unfiltered samples.</param>
    /// <param name="width">The /Width.</param>
    /// <param name="height">The /Height.</param>
    /// <param name="bits">The /BitsPerComponent.</param>
    /// <param name="space">The /ColorSpace.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary ImageDictionary(KnownName? filter, int width, int height, int bits, KnownName space)
    {
        var dictionary = new PdfDictionary(null);
        if (filter is { } name)
        {
            dictionary.Add(KnownName.Filter, PdfValue.FromName(name));
        }

        dictionary.Add(KnownName.Width, PdfValue.FromInteger(width));
        dictionary.Add(KnownName.Height, PdfValue.FromInteger(height));
        dictionary.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(bits));
        dictionary.Add(KnownName.ColorSpace, PdfValue.FromName(space));
        return dictionary;
    }

    /// <summary>Gets the bytes in one packed bilevel row.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The row length.</returns>
    private static int Stride(int width) => (width + ByteBits - 1) / ByteBits;

    /// <summary>Turns noise into one of three image shapes: the noise itself, horizontal stripes, or blocks.</summary>
    /// <param name="noise">Random packed rows.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="shape">0 for noise, 1 for stripes, 2 for blocks.</param>
    /// <returns>The rows, with clear padding.</returns>
    private static byte[] Shape(byte[] noise, int width, int height, int shape)
    {
        var stride = Stride(width);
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
        var stride = Stride(width);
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
    /// <param name="size">The image size.</param>
    /// <returns>The packed rows.</returns>
    private static byte[] Stripes(ImageSize size)
    {
        var stride = Stride(size.Width);
        var rows = new byte[stride * size.Height];
        for (var y = 0; y < size.Height; y += StripePeriod)
        {
            rows.AsSpan(y * stride, stride).Fill(byte.MaxValue);
        }

        return rows;
    }

    /// <summary>A bilevel image.</summary>
    /// <param name="Width">The width in pixels.</param>
    /// <param name="Height">The height in pixels.</param>
    /// <param name="Rows">The packed rows with clear padding.</param>
    private sealed record BilevelSample(int Width, int Height, byte[] Rows);

    /// <summary>An 8-bit grey or RGB image.</summary>
    /// <param name="Width">The width in pixels.</param>
    /// <param name="Height">The height in pixels.</param>
    /// <param name="Components">1 for grey or 3 for RGB.</param>
    /// <param name="Samples">The samples, interleaved by pixel.</param>
    private sealed record ColorSample(int Width, int Height, int Components, byte[] Samples);
}
