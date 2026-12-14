// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images.Jpeg;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that any image, whatever its shape, codec and options, is left alone or replaced by a readable stream.</summary>
public sealed class ImageRecoderFuzzTests
{
    /// <summary>The number of generated images to recode.</summary>
    private const int Samples = 3000;

    /// <summary>The bits of a full sample.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits of a half sample.</summary>
    private const int NibbleBits = 4;

    /// <summary>The components of a colour image.</summary>
    private const int Rgb = 3;

    /// <summary>The resolution an image is downsampled to when downsampling is on.</summary>
    private const int TargetDpi = 72;

    /// <summary>A quality high enough to keep full colour.</summary>
    private const int HighQuality = 90;

    /// <summary>A quality low enough to subsample colour.</summary>
    private const int LowQuality = 40;

    /// <summary>A target resolution that shrinks a sharp image by less than half.</summary>
    private const int ModestDpi = 350;

    /// <summary>A resolution far above the target.</summary>
    private const float SharpPpi = 600;

    /// <summary>A resolution below the target.</summary>
    private const float SoftPpi = 50;

    /// <summary>The number of independent on and off choices in each group.</summary>
    private const int Switches = 6;

    /// <summary>Divides a length or a range in two.</summary>
    private const int Halves = 2;

    /// <summary>One roll in this many, plus one, sets an image's mark.</summary>
    private const int MarkOdds = 7;

    /// <summary>The number of images each targeted property builds.</summary>
    private const int FocusedSamples = 40;

    /// <summary>The largest side of a tiny image.</summary>
    private const int TinySide = 4;

    /// <summary>The smallest side of an image large enough to have many colours.</summary>
    private const int Side = 64;

    /// <summary>A seed that gives an image a soft mask with a matte.</summary>
    private const int MatteSeed = 6;

    /// <summary>A seed that gives an image no mask.</summary>
    private const int PlainSeed = 2;

    /// <summary>The pattern of random bytes.</summary>
    private const int Noise = 2;

    /// <summary>The pattern of a smooth colour ramp.</summary>
    private const int Gradient = 3;

    /// <summary>The step between neighbouring pixels of a ramp.</summary>
    private const int RampStep = 2;

    /// <summary>The first xorshift step.</summary>
    private const int FirstShift = 13;

    /// <summary>The second xorshift step.</summary>
    private const int SecondShift = 17;

    /// <summary>The third xorshift step.</summary>
    private const int ThirdShift = 5;

    /// <summary>The widths generated, including none.</summary>
    private static readonly int[] Widths = [0, 1, 16, 64, 128];

    /// <summary>The heights generated.</summary>
    private static readonly int[] Heights = [1, 16, 64, 128];

    /// <summary>The sample patterns: flat, black and white, and noise.</summary>
    private static readonly int[] Patterns = [0, 1, 2];

    /// <summary>The resolutions an image is downsampled to; zero turns downsampling off.</summary>
    private static readonly int[] TargetDpis = [0, TargetDpi];

    /// <summary>The sharpest resolutions an image is drawn at.</summary>
    private static readonly float[] Resolutions = [SharpPpi, SoftPpi, float.PositiveInfinity];

    /// <summary>How often the image is used.</summary>
    private static readonly int[] UseCounts = [0, 1];

    /// <summary>The JBIG2 codings allowed.</summary>
    private static readonly PdfJbig2Mode[] Jbig2Modes = [PdfJbig2Mode.Off, PdfJbig2Mode.Lossless, PdfJbig2Mode.Lossy];

    /// <summary>The JPEG qualities asked for.</summary>
    private static readonly int[] Qualities = [LowQuality, HighQuality];

    /// <summary>The image shapes generated.</summary>
    private enum Kind
    {
        /// <summary>Eight-bit grey samples.</summary>
        Gray = 0,

        /// <summary>Eight-bit colour samples.</summary>
        Color = 1,

        /// <summary>One-bit samples.</summary>
        Bilevel = 2,

        /// <summary>A stencil mask.</summary>
        Stencil = 3,

        /// <summary>A JPEG compressed image.</summary>
        Jpeg = 4,

        /// <summary>A JBIG2 image.</summary>
        Jbig2 = 5,

        /// <summary>A JPEG 2000 image.</summary>
        Jpx = 6,

        /// <summary>An image behind a crypt filter.</summary>
        Crypt = 7,

        /// <summary>An eight-bit fax image.</summary>
        Fax = 8,

        /// <summary>An indexed image, which lossy recoding does not handle.</summary>
        Indexed = 9,

        /// <summary>A four-bit image.</summary>
        Nibble = 10,
    }

    /// <summary>A recoded image is either left alone or replaced by a stream with a positive size.</summary>
    [Test]
    public void EveryImageIsLeftAloneOrReplaced()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var store = document.Objects;

        // The marks make an image awkward, so each is rare enough for plain images to reach the encoders.
        var marked = Gen.Int[0, MarkOdds].Select(static roll => roll == 0).Array[Switches];
        var images = Gen.Select(Gen.Enum<Kind>(), Gen.OneOf(Widths), Gen.OneOf(Heights), Gen.OneOf(Patterns), Gen.Int[0, int.MaxValue], marked);
        var settings = Gen.Select(Gen.Bool.Array[Switches], Gen.OneOf(TargetDpis), Gen.OneOf(Resolutions), Gen.OneOf(UseCounts), Gen.OneOf(Jbig2Modes), Gen.OneOf(Qualities));
        Gen.Select(images, settings).Sample(
            (image, setting) =>
            {
                var (kind, width, height, pattern, seed, marks) = image;
                var (flags, dpi, ppi, uses, jbig2, quality) = setting;
                var spec = new Spec(kind, width, height, pattern, seed, marks);
                var options = new PdfOptimizeOptions
                {
                    AllowLossyImages = flags[0],
                    ImageCodec = flags[1] ? PdfOptimizeImageCodec.Jpeg2000 : PdfOptimizeImageCodec.Jpeg,
                    ColorImageDpi = dpi,
                    GrayImageDpi = dpi,
                    MonochromeImageDpi = dpi,
                    JpegQuality = quality,
                    EncodeBilevelAsCcitt = flags[2],
                };
                var recoder = new ImageRecoder();
                var codec = flags[Switches - 1] ? new RefusingCodec() : null;
                recoder.Configure(options, new(new() { Images = codec }), store, flags[3], jbig2, CancellationToken.None);
                var outcome = recoder.Recode(Build(store, spec), new(ppi, uses, flags[Switches - Halves]), marks[0]);
                var sound = outcome.Stream is not { } stream
                    || (stream.Dictionary.GetInt32(KnownName.Width, 0) > 0 && stream.Dictionary.GetInt32(KnownName.Height, 0) > 0);
                recoder.Clear();
                return sound;
            },
            iter: Samples);
    }

    /// <summary>An image of a few pixels is smaller than any encoded file, so it is kept.</summary>
    [Test]
    public void TinyImagesAreNotWorthEncoding() =>
        Gen.Select(Gen.Int[1, TinySide], Gen.Int[1, TinySide], Gen.Bool).Sample(
            static (width, height, jpx) =>
            {
                var spec = new Spec(Kind.Color, width, height, 0, PlainSeed, new bool[Switches]);
                return Recoded(spec, Downsampling(jpx, true), null).Stream is null;
            },
            iter: FocusedSamples);

    /// <summary>A sharp photograph is shrunk to the target resolution.</summary>
    [Test]
    public void ASharpPhotographIsShrunk() =>
        Gen.Select(Gen.Int[Side, Side + Side], Gen.Bool).Sample(
            static (side, jpx) =>
            {
                var spec = new Spec(Kind.Color, side, side, Noise, PlainSeed, new bool[Switches]);
                return Recoded(spec, Downsampling(jpx, true), null).Stream is { } stream && stream.Dictionary.GetInt32(KnownName.Width, 0) < side;
            },
            iter: FocusedSamples);

    /// <summary>An image blended with a matte keeps its size, as its mask must still line up.</summary>
    [Test]
    public void AMatteMaskKeepsTheSize() =>
        Gen.Int[Side, Side + Side].Sample(
            static side =>
            {
                var spec = new Spec(Kind.Color, side, side, Gradient, MatteSeed, new bool[Switches]);
                return Recoded(spec, Downsampling(false, true), null).Stream is not { } stream || stream.Dictionary.GetInt32(KnownName.Width, 0) == side;
            },
            iter: FocusedSamples);

    /// <summary>A JPEG saved above the asked quality is rewritten at its own size; a drawn-large one shrinks; bytes that are no JPEG are kept.</summary>
    [Test]
    public void JpegsAreRewrittenWhenSharpOrLarge() =>
        Gen.Int[Side, Side + Side].Sample(
            static side =>
            {
                var plain = new Spec(Kind.Jpeg, side, side, Gradient, PlainSeed, new bool[Switches]);

                // This mark leaves the samples uncompressed behind the /DCTDecode filter.
                var marks = new bool[Switches];
                marks[1] = true;
                var sameSize = Downsampling(false, true) with { ColorImageDpi = 0, JpegQuality = LowQuality };
                return Recoded(plain, sameSize, null).Stream is { } rewritten && rewritten.Dictionary.GetInt32(KnownName.Width, 0) == side
                    && Recoded(plain, Downsampling(false, true), null).Stream is { } shrunk && shrunk.Dictionary.GetInt32(KnownName.Width, 0) < side
                    && Recoded(plain with { Marks = marks }, Downsampling(false, true), null).Stream is null;
            },
            iter: FocusedSamples);

    /// <summary>A sharp bilevel image is shrunk; one cut short cannot be, and is kept.</summary>
    [Test]
    public void SharpBilevelImagesAreShrunkWhenWhole() =>
        Gen.Int[Side, Side + Side].Sample(
            static side =>
            {
                var spec = new Spec(Kind.Bilevel, side, side, Noise, PlainSeed, new bool[Switches]);
                var options = Downsampling(false, true) with { MonochromeImageDpi = TargetDpi };
                return Recoded(spec, options, null).Stream is { } shrunk && shrunk.Dictionary.GetInt32(KnownName.Width, 0) < side
                    && Recoded(spec with { Kept = 1 }, options, null).Stream is null;
            },
            iter: FocusedSamples);

    /// <summary>A JPEG whose declared size is wrong is kept.</summary>
    [Test]
    public void AMisdeclaredJpegIsKept() =>
        Gen.Int[Side, Side + Side].Sample(
            static side =>
            {
                var marks = new bool[Switches];
                marks[Switches - 1] = true;
                return Recoded(new(Kind.Jpeg, side, side, Gradient, PlainSeed, marks), Downsampling(false, true), null).Stream is null;
            },
            iter: FocusedSamples);

    /// <summary>An image whose host codec cannot resample it is kept.</summary>
    [Test]
    public void AFailedResampleKeepsTheImage() =>
        Gen.Select(Gen.Int[Side, Side + Side], Gen.Bool).Sample(
            static (side, jpx) =>
            {
                var spec = new Spec(Kind.Color, side, side, Noise, PlainSeed, new bool[Switches]);

                // Less than a halving, so the host resampler is asked rather than a whole-pixel box average.
                var options = Downsampling(jpx, true) with { ColorImageDpi = ModestDpi };
                return Recoded(spec, options, new RefusingCodec()).Stream is null;
            },
            iter: FocusedSamples);

    /// <summary>A smooth photograph saves smaller as lossless JPEG 2000 when lossy changes are not allowed.</summary>
    [Test]
    public void LosslessJpeg2000KeepsASmoothImage() =>
        Gen.Int[Side, Side + Side].Sample(
            static side =>
            {
                var spec = new Spec(Kind.Color, side, side, Gradient, PlainSeed, new bool[Switches]);
                var outcome = Recoded(spec, Downsampling(true, false), null);
                return outcome.Stream is not null && outcome.Note.Contains("lossless JPEG 2000", StringComparison.Ordinal);
            },
            iter: FocusedSamples);

    /// <summary>Makes options that downsample to the target resolution.</summary>
    /// <param name="jpx">Whether to write JPEG 2000.</param>
    /// <param name="lossy">Whether lossy changes are allowed.</param>
    /// <returns>The options.</returns>
    private static PdfOptimizeOptions Downsampling(bool jpx, bool lossy) => new()
    {
        AllowLossyImages = lossy,
        ImageCodec = jpx ? PdfOptimizeImageCodec.Jpeg2000 : PdfOptimizeImageCodec.Jpeg,
        ColorImageDpi = TargetDpi,
        GrayImageDpi = TargetDpi,
    };

    /// <summary>Recodes one image drawn well above the target resolution.</summary>
    /// <param name="spec">The image.</param>
    /// <param name="options">The options.</param>
    /// <param name="codec">The host image codec, or <see langword="null"/>.</param>
    /// <returns>The outcome.</returns>
    private static ImageOutcome Recoded(Spec spec, in PdfOptimizeOptions options, IPdfImageCodec? codec)
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var recoder = new ImageRecoder();
        recoder.Configure(options, new(new() { Images = codec }), document.Objects, true, PdfJbig2Mode.Off, CancellationToken.None);
        var outcome = recoder.Recode(Build(document.Objects, spec), new(SharpPpi, 1, false), false);
        recoder.Clear();
        return outcome;
    }

    /// <summary>Builds an image stream from its description.</summary>
    /// <param name="store">The owning store.</param>
    /// <param name="spec">The description.</param>
    /// <returns>The image.</returns>
    private static PdfStream Build(PdfObjectStore store, Spec spec)
    {
        var dictionary = new PdfDictionary(store);
        dictionary.Set(KnownName.Width, PdfValue.FromInteger(spec.Width));
        dictionary.Set(KnownName.Height, PdfValue.FromInteger(spec.Height));
        Color(store, dictionary, spec);
        Filter(dictionary, spec);
        Mask(store, dictionary, spec);
        var data = SampleBytes(spec);
        if (spec.Kind == Kind.Jpeg && !spec.Marks[1])
        {
            data = Compressed(spec, data);
        }

        if (spec.Marks[Switches - 1])
        {
            // The declared width no longer matches the data.
            dictionary.Set(KnownName.Width, PdfValue.FromInteger(spec.Width + 1));
        }

        var half = spec.Marks[2] && data.Length > 1 ? data[..(data.Length / Halves)] : data;
        return new(dictionary, spec.Kept is { } kept ? half[..kept] : half);
    }

    /// <summary>Sets the sample depth and colour space the shape asks for.</summary>
    /// <param name="store">The owning store.</param>
    /// <param name="dictionary">The image dictionary.</param>
    /// <param name="spec">The description.</param>
    private static void Color(PdfObjectStore store, PdfDictionary dictionary, Spec spec)
    {
        var bits = spec.Kind switch
        {
            Kind.Bilevel or Kind.Stencil => 1,
            Kind.Nibble => NibbleBits,
            _ => ByteBits,
        };
        dictionary.Set(KnownName.BitsPerComponent, PdfValue.FromInteger(bits));
        var color = spec.Kind is Kind.Color or Kind.Jpeg;
        dictionary.Set(KnownName.ColorSpace, PdfValue.FromName(color ? KnownName.DeviceRGB : KnownName.DeviceGray));
        if (spec.Kind == Kind.Stencil)
        {
            dictionary.Set(KnownName.ImageMask, PdfValue.FromBoolean(true));
        }

        if (spec.Kind != Kind.Indexed)
        {
            return;
        }

        var lookup = PdfValue.FromString("\0\0\0\u0001\u0001\u0001"u8.ToArray());
        var table = new PdfArray(store, [PdfValue.FromName(KnownName.Indexed), PdfValue.FromName(KnownName.DeviceRGB), PdfValue.FromInteger(1), lookup]);
        dictionary.Set(KnownName.ColorSpace, PdfValue.FromArray(table));
    }

    /// <summary>Names the image's filter and any settings for it.</summary>
    /// <param name="dictionary">The image dictionary.</param>
    /// <param name="spec">The description.</param>
    private static void Filter(PdfDictionary dictionary, Spec spec)
    {
        KnownName? filter = spec.Kind switch
        {
            Kind.Jpeg => KnownName.DCTDecode,
            Kind.Jbig2 => KnownName.JBIG2Decode,
            Kind.Jpx => KnownName.JPXDecode,
            Kind.Crypt => KnownName.Crypt,
            Kind.Fax => KnownName.CCITTFaxDecode,
            _ => null,
        };
        if (filter is { } name)
        {
            dictionary.Set(KnownName.Filter, PdfValue.FromName(name));
        }

        if (spec.Marks[3])
        {
            var parameters = new PdfDictionary(dictionary.Owner);
            parameters.Set(KnownName.ColorTransform, PdfValue.FromInteger(0));
            dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
        }

        if (spec.Marks[4])
        {
            dictionary.Set(KnownName.Decode, PdfValue.FromArray(new(dictionary.Owner, [PdfValue.FromInteger(1), PdfValue.FromInteger(0)])));
        }
    }

    /// <summary>Gives some images a soft mask with a matte, or a colour key.</summary>
    /// <param name="store">The owning store.</param>
    /// <param name="dictionary">The image dictionary.</param>
    /// <param name="spec">The description.</param>
    private static void Mask(PdfObjectStore store, PdfDictionary dictionary, Spec spec)
    {
        var seed = unchecked((uint)spec.Seed);
        if (seed % Rgb == 0)
        {
            var mask = new PdfDictionary(store);
            if (seed % Halves == 0)
            {
                mask.Set(store.Names.Intern("Matte"u8), PdfValue.FromArray(new(store, [PdfValue.FromInteger(0)])));
            }

            dictionary.Set(KnownName.SMask, PdfValue.FromStream(new(mask, [0])));
        }
        else if (seed % NibbleBits == 1)
        {
            dictionary.Set(KnownName.Mask, PdfValue.FromArray(new(store, [PdfValue.FromInteger(0), PdfValue.FromInteger(1)])));
        }
    }

    /// <summary>Makes flat, black and white or many coloured samples.</summary>
    /// <param name="spec">The description.</param>
    /// <returns>The samples.</returns>
    private static byte[] SampleBytes(Spec spec)
    {
        var components = spec.Kind is Kind.Color or Kind.Jpeg ? Rgb : 1;
        var data = new byte[Math.Max(1, spec.Width) * spec.Height * components];
        var state = unchecked((uint)spec.Seed) | 1;
        for (var i = 0; spec.Pattern != 0 && i < data.Length; i++)
        {
            // A xorshift sequence, so the noise repeats for the same seed.
            state ^= state << FirstShift;
            state ^= state >> SecondShift;
            state ^= state << ThirdShift;
            var noise = (byte)(state >> ByteBits);
            var extreme = noise < byte.MaxValue / Halves ? byte.MinValue : byte.MaxValue;
            data[i] = spec.Pattern == 1 ? extreme : noise;
        }

        if (spec.Pattern == Gradient)
        {
            Ramp(data, Math.Max(1, spec.Width), components);
        }

        return data;
    }

    /// <summary>Fills samples with a ramp: the first component rises across, the others down.</summary>
    /// <param name="data">The samples.</param>
    /// <param name="width">The pixels in a row.</param>
    /// <param name="components">The components in a pixel.</param>
    private static void Ramp(byte[] data, int width, int components)
    {
        for (var i = 0; i < data.Length; i++)
        {
            var pixel = i / components;
            var position = i % components == 0 ? pixel % width : pixel / width;
            data[i] = unchecked((byte)(position * RampStep));
        }
    }

    /// <summary>Compresses colour samples as a JPEG.</summary>
    /// <param name="spec">The description.</param>
    /// <param name="samples">The samples.</param>
    /// <returns>The JPEG bytes, or the samples when there is no image to compress.</returns>
    private static byte[] Compressed(Spec spec, byte[] samples)
    {
        if (spec.Width == 0)
        {
            return samples;
        }

        var pixels = default(PooledBuffer);
        try
        {
            ImagePixels.FromSamples(samples, Rgb, spec.Width * spec.Height, ref pixels);
            var output = new ArrayBufferWriter<byte>();
            ImagePixels.EncodeJpeg(
                pixels.WrittenSpan,
                new(spec.Width, spec.Height, Rgb),
                new(HighQuality, 0),
                JpegChromaSubsampling.Yuv444,
                output,
                CancellationToken.None);
            return output.WrittenSpan.ToArray();
        }
        finally
        {
            pixels.Dispose();
        }
    }

    /// <summary>A host codec that declines every request, so resampling fails.</summary>
    private sealed class RefusingCodec : IPdfImageCodec
    {
        /// <inheritdoc/>
        public bool TryDecodeJpeg(ReadOnlySpan<byte> encoded, PdfImagePixelLayout layout, Span<byte> pixels) => false;

        /// <inheritdoc/>
        public byte[]? EncodeJpeg(ReadOnlySpan<byte> pixels, PdfImagePixelLayout layout, int quality) => null;

        /// <inheritdoc/>
        public bool Resample(ReadOnlySpan<byte> source, PdfImagePixelLayout layout, int width, int height, Span<byte> output) => false;
    }

    /// <summary>The description of a generated image.</summary>
    /// <param name="Kind">The shape.</param>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    /// <param name="Pattern">Zero for flat, one for black and white, two for noise.</param>
    /// <param name="Seed">Selects the noise and the mask.</param>
    /// <param name="Marks">Whether it is a mask, not really compressed, truncated, or has decode settings.</param>
    private sealed record Spec(Kind Kind, int Width, int Height, int Pattern, int Seed, bool[] Marks)
    {
        /// <summary>Gets the number of data bytes kept, or <see langword="null"/> to keep them all.</summary>
        public int? Kept { get; init; }
    }
}
