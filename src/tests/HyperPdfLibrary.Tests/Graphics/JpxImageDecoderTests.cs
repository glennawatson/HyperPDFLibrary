// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Graphics;

/// <summary>
/// Tests the PDF side of JPXDecode images: how the file's channels map to a colour space, the dictionary's colour space
/// taking precedence, /SMaskInData, damaged data, and display reduction with its full-size fallback.
/// </summary>
public sealed class JpxImageDecoderTests
{
    /// <summary>The image size.</summary>
    internal static readonly ImageSize Size = new(Width, Height);

    /// <summary>The image width.</summary>
    private const int Width = 20;

    /// <summary>The image height.</summary>
    private const int Height = 12;

    /// <summary>The bits per sample.</summary>
    private const int SampleBits = 8;

    /// <summary>The channels of an RGBA image.</summary>
    private const int RgbaChannels = 4;

    /// <summary>The offset of alpha in a BGRA pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The wavelet levels of files that can be reduced.</summary>
    private const int Levels = 3;

    /// <summary>The /SMaskInData value that makes the opacity channel a soft mask.</summary>
    private const int SoftMask = 1;

    /// <summary>A reduction of one level halves each side.</summary>
    private const int Half = 2;

    /// <summary>The entries in the Indexed palette.</summary>
    private const int PaletteEntries = 2;

    /// <summary>A reduction larger than a file with no wavelet levels allows.</summary>
    private const int PastTheLevels = 2;

    /// <summary>The channels of an RGB or luma-chroma image.</summary>
    private const int ThreeChannels = 3;

    /// <summary>The offset of the red chroma channel in a luma-chroma pixel.</summary>
    private const int RedChromaOffset = 2;

    /// <summary>The offset of red in a BGRA pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>The middle 8-bit sample, which is zero chroma.</summary>
    private const byte MidSample = 128;

    /// <summary>The first pixel's bit in a packed byte.</summary>
    private const int TopBit = 0x80;

    /// <summary>The palette of the Indexed case: red then green.</summary>
    private static readonly byte[] Palette = [0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00];

    /// <summary>Verifies that a grey or RGB file with no dictionary colour space decodes to the same pixels as its samples stored unfiltered.</summary>
    /// <param name="components">1 for grey or 3 for RGB.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task FileColourSpaceMatchesUnfilteredSamples(int components, CancellationToken cancellationToken)
    {
        var samples = CodecTestImages.Gradient(Size, components);
        var jpx = Encode(samples, components, Levels, Jpeg2000AlphaAssociation.None, cancellationToken);
        var space = components == 1 ? KnownName.DeviceGray : KnownName.DeviceRGB;

        var fromJpx = PdfImageDecoder.Decode(CodecTestImages.Image(KnownName.JPXDecode, Size, 0, null, jpx), null, cancellationToken);
        var fromSamples = PdfImageDecoder.Decode(CodecTestImages.Image(null, Size, SampleBits, space, samples), null, cancellationToken);

        await Assert.That(fromJpx).IsNotNull();
        await Assert.That(fromJpx!.Pixels).IsEquivalentTo(fromSamples!.Pixels);
    }

    /// <summary>Verifies that an Indexed colour space in the dictionary reads the file's single channel as palette indexes.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryIndexedSpaceReadsPaletteIndexes(CancellationToken cancellationToken)
    {
        var indexes = new byte[Width * Height];
        for (var i = 0; i < indexes.Length; i++)
        {
            indexes[i] = (byte)(i % PaletteEntries);
        }

        var jpx = Encode(indexes, 1, Levels, Jpeg2000AlphaAssociation.None, cancellationToken);
        var fromJpx = CodecTestImages.Image(KnownName.JPXDecode, Size, SampleBits, null, jpx);
        fromJpx.Dictionary.Add(KnownName.ColorSpace, PdfValue.FromArray(Indexed()));
        var fromSamples = CodecTestImages.Image(null, Size, SampleBits, null, indexes);
        fromSamples.Dictionary.Add(KnownName.ColorSpace, PdfValue.FromArray(Indexed()));

        var decoded = PdfImageDecoder.Decode(fromJpx, null, cancellationToken);
        await Assert.That(decoded).IsNotNull();
        await Assert.That(decoded!.Pixels).IsEquivalentTo(PdfImageDecoder.Decode(fromSamples, null, cancellationToken)!.Pixels);
    }

    /// <summary>Verifies that /SMaskInData 1 applies the file's opacity channel, and that without it the image is opaque.</summary>
    /// <param name="softMaskInData">The /SMaskInData value.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(SoftMask)]
    public async Task SoftMaskInDataControlsTheOpacityChannel(int softMaskInData, CancellationToken cancellationToken)
    {
        // The left half is fully transparent and the right half opaque.
        var samples = CodecTestImages.Gradient(Size, RgbaChannels);
        for (var i = 0; i < Width * Height; i++)
        {
            samples[(i * RgbaChannels) + AlphaOffset] = (i % Width) < Width / Half ? (byte)0 : byte.MaxValue;
        }

        var jpx = Encode(samples, RgbaChannels, Levels, Jpeg2000AlphaAssociation.Straight, cancellationToken);
        var stream = CodecTestImages.Image(KnownName.JPXDecode, Size, 0, null, jpx);
        stream.Dictionary.Add(KnownName.SMaskInData, PdfValue.FromInteger(softMaskInData));
        var image = PdfImageDecoder.Decode(stream, null, cancellationToken);

        await Assert.That(image).IsNotNull();
        var left = image!.Pixels[AlphaOffset];
        var right = image.Pixels[((Width - 1) * RgbaChannels) + AlphaOffset];
        await Assert.That(left).IsEqualTo(softMaskInData == SoftMask ? (byte)0 : byte.MaxValue);
        await Assert.That(right).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Verifies that a JPX image mask paints where its samples are dark, as the same mask stored as 1-bit rows does.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ImageMaskMatchesTheSameMaskStoredAsBits(CancellationToken cancellationToken)
    {
        // The left half is dark, the right half light, so the mask paints the left half.
        var samples = new byte[Width * Height];
        const int rowBytes = (Width + SampleBits - 1) / SampleBits;
        var bits = new byte[rowBytes * Height];
        for (var y = 0; y < Height; y++)
        {
            for (var x = Width / Half; x < Width; x++)
            {
                samples[(y * Width) + x] = byte.MaxValue;
                bits[(y * rowBytes) + (x / SampleBits)] |= (byte)(TopBit >> (x % SampleBits));
            }
        }

        var fromJpx = CodecTestImages.Image(KnownName.JPXDecode, Size, 0, null, Encode(samples, 1, Levels, Jpeg2000AlphaAssociation.None, cancellationToken));
        fromJpx.Dictionary.Add(KnownName.ImageMask, PdfValue.FromBoolean(true));
        var fromBits = CodecTestImages.Image(null, Size, 1, null, bits);
        fromBits.Dictionary.Add(KnownName.ImageMask, PdfValue.FromBoolean(true));

        var decoded = PdfImageDecoder.Decode(fromJpx, null, cancellationToken);
        await Assert.That(decoded is { IsStencilMask: true }).IsTrue();
        await Assert.That(decoded!.Pixels).IsEquivalentTo(PdfImageDecoder.Decode(fromBits, null, cancellationToken)!.Pixels);
    }

    /// <summary>Verifies that a file's ICC profile, here a linear grey, colours the image when the dictionary names no colour space.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmbeddedProfileColoursTheImage(CancellationToken cancellationToken)
    {
        var samples = CodecTestImages.Gradient(Size, 1);
        var profile = IccTestProfileBuilder.Profile(
            IccTestProfileBuilder.Version2,
            "GRAY",
            "XYZ ",
            new IccTestProfileBuilder.Tag("kTRC", IccTestProfileBuilder.GammaCurve(1)));
        var jpx = Encode(samples, 1, Levels, new Jpeg2000FileOptions(Jpeg2000ColorSpace.Automatic, Jpeg2000AlphaAssociation.None, profile), cancellationToken);

        var fromProfile = PdfImageDecoder.Decode(CodecTestImages.Image(KnownName.JPXDecode, Size, 0, null, jpx), null, cancellationToken);
        var asDeviceGray = PdfImageDecoder.Decode(CodecTestImages.Image(KnownName.JPXDecode, Size, 0, KnownName.DeviceGray, jpx), null, cancellationToken);

        // Linear grey is lighter than sRGB-encoded grey at the same sample, so the two decodes differ only if the profile is used.
        await Assert.That(fromProfile).IsNotNull();
        await Assert.That(fromProfile!.Pixels.AsSpan().SequenceEqual(asDeviceGray!.Pixels)).IsFalse();
    }

    /// <summary>Verifies that a file declared sYCC converts its luma and chroma channels to RGB.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SyccFileConvertsToRgb(CancellationToken cancellationToken)
    {
        // Mid luma, neutral blue chroma and full red chroma make a red.
        var samples = new byte[Width * Height * ThreeChannels];
        for (var i = 0; i < samples.Length; i += ThreeChannels)
        {
            samples[i] = MidSample;
            samples[i + 1] = MidSample;
            samples[i + RedChromaOffset] = byte.MaxValue;
        }

        var jpx = Encode(samples, ThreeChannels, Levels, new Jpeg2000FileOptions(Jpeg2000ColorSpace.Sycc, Jpeg2000AlphaAssociation.None, ReadOnlyMemory<byte>.Empty), cancellationToken);
        var image = PdfImageDecoder.Decode(CodecTestImages.Image(KnownName.JPXDecode, Size, 0, null, jpx), null, cancellationToken);

        await Assert.That(image).IsNotNull();
        await Assert.That(image!.Pixels[RedOffset]).IsGreaterThan(image.Pixels[0]);
    }

    /// <summary>Verifies that a cut-off file gives no image rather than an exception.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TruncatedFileGivesNoImage(CancellationToken cancellationToken)
    {
        var jpx = Encode(CodecTestImages.Gradient(Size, 1), 1, Levels, Jpeg2000AlphaAssociation.None, cancellationToken);

        var image = PdfImageDecoder.Decode(CodecTestImages.Image(KnownName.JPXDecode, Size, 0, null, jpx[..(jpx.Length / Half)]), null, cancellationToken);

        await Assert.That(image).IsNull();
    }

    /// <summary>Verifies that a reduction the file's wavelet levels allow halves the image.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReductionWithinTheLevelsHalvesTheImage(CancellationToken cancellationToken)
    {
        var image = DecodeReduced(Levels, 1, cancellationToken);

        await Assert.That(image).IsNotNull();
        await Assert.That(image!.Width).IsEqualTo(Width / Half);
        await Assert.That(image.Height).IsEqualTo(Height / Half);
    }

    /// <summary>Verifies that a reduction past the file's wavelet levels decodes the image in full instead of failing.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReductionPastTheLevelsDecodesInFull(CancellationToken cancellationToken)
    {
        var image = DecodeReduced(0, PastTheLevels, cancellationToken);

        await Assert.That(image).IsNotNull();
        await Assert.That(image!.Width).IsEqualTo(Width);
        await Assert.That(image.Height).IsEqualTo(Height);
    }

    /// <summary>Encodes 8-bit samples losslessly as JP2.</summary>
    /// <param name="samples">The samples, interleaved by pixel.</param>
    /// <param name="components">The channels of a pixel.</param>
    /// <param name="levels">The wavelet decomposition levels.</param>
    /// <param name="alpha">How the last channel is opacity, if it is.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The file.</returns>
    internal static byte[] Encode(byte[] samples, int components, int levels, Jpeg2000AlphaAssociation alpha, CancellationToken cancellationToken) =>
        Encode(samples, components, levels, new Jpeg2000FileOptions(Jpeg2000ColorSpace.Automatic, alpha, ReadOnlyMemory<byte>.Empty), cancellationToken);

    /// <summary>Encodes 8-bit samples losslessly as JP2 with the given colour boxes.</summary>
    /// <param name="samples">The samples, interleaved by pixel.</param>
    /// <param name="components">The channels of a pixel.</param>
    /// <param name="levels">The wavelet decomposition levels.</param>
    /// <param name="file">The declared colour space, opacity and ICC profile.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The file.</returns>
    internal static byte[] Encode(byte[] samples, int components, int levels, in Jpeg2000FileOptions file, CancellationToken cancellationToken)
    {
        var layout = new Jpeg2000PackedLayout(Size, components, SampleBits);
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = levels, TileSize = Size };
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJp2(samples, in layout, in options, in file, output, cancellationToken);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Encodes a grey gradient and decodes it with a display reduction.</summary>
    /// <param name="levels">The file's wavelet levels.</param>
    /// <param name="reduction">The reduction asked for.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The image.</returns>
    private static PdfImageData? DecodeReduced(int levels, int reduction, CancellationToken cancellationToken)
    {
        var jpx = Encode(CodecTestImages.Gradient(Size, 1), 1, levels, Jpeg2000AlphaAssociation.None, cancellationToken);
        var stream = CodecTestImages.Image(KnownName.JPXDecode, Size, SampleBits, KnownName.DeviceGray, jpx);
        var header = ImageHeader.FromXObject(stream.Dictionary)!.Value;
        var pools = new ScratchPools();
        try
        {
            return JpxImageDecoder.Decode(header, jpx, 0, reduction, pools, cancellationToken);
        }
        finally
        {
            pools.Close();
        }
    }

    /// <summary>Builds <c>[/Indexed /DeviceRGB 1 &lt;FF0000 00FF00&gt;]</c>.</summary>
    /// <returns>The colour space array.</returns>
    private static PdfArray Indexed()
    {
        var array = new PdfArray(null);
        array.Add(PdfValue.FromName(KnownName.Indexed));
        array.Add(PdfValue.FromName(KnownName.DeviceRGB));
        array.Add(PdfValue.FromInteger(1));
        array.Add(PdfValue.FromString(Palette));
        return array;
    }
}
