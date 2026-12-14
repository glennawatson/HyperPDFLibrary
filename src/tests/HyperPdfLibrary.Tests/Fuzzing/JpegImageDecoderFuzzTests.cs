// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Render.Skia.Images;
using HyperPdfLibrary.Tests.Graphics.Jpeg;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks provider and managed JPEG paths against the known constant value of each encoded block.</summary>
public sealed class JpegImageDecoderFuzzTests
{
    /// <summary>A valid frame with an undefined scan table is unsupported, not an array of partial pixels.</summary>
    /// <param name="cancellationToken">Cancels reading or decoding the JPEG.</param>
    [Test]
    public void UndeclaredScanTablesCannotDecode(CancellationToken cancellationToken) => Gen.Byte.Sample(level =>
    {
        var data = JpegTestEncoder.Encode(new(1, 1, 1, 0, 0), [level]);
        var scan = data.AsSpan().IndexOf((ReadOnlySpan<byte>)[JpegMarkers.MarkerPrefix, JpegMarkers.StartOfScan]);
        data[scan + 0x06] = 0x33;
        return JpegImageDecoder.TryReadFrame(data, out var frame, cancellationToken) && frame.Components == 1
            && JpegImageDecoder.Decode(default, data, 0, null, 0, null, cancellationToken) is { UnsupportedCodec: PdfImageCodec.Jpeg, Pixels.Length: 0 };
    });

    /// <summary>Oversized frame headers are refused before allocating any sample storage.</summary>
    /// <param name="cancellationToken">Cancels reading the JPEG header.</param>
    [Test]
    public void FrameSizeLimitsPrecedeDecoding(CancellationToken cancellationToken) => Gen.Byte.Sample(level =>
    {
        const ushort oversized = 17_000;
        const ushort implausible = 10_000;
        var data = JpegTestEncoder.Encode(new(1, 1, 1, 0, 0), [level]);
        var dimensions = data.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xFF, JpegMarkers.BaselineFrame]) + 0x05;
        foreach (var side in new[] { oversized, implausible })
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(dimensions), side);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(dimensions + sizeof(ushort)), side);
            var result = JpegImageDecoder.Decode(default, data, 0, null, 0, null, cancellationToken);
            if (side == oversized ? result is not null : result?.UnsupportedCodec != PdfImageCodec.Jpeg)
            {
                return false;
            }
        }

        return JpegImageDecoder.IsUnreadable(new InvalidDataException()) && JpegImageDecoder.IsUnreadable(new NotSupportedException())
            && !JpegImageDecoder.IsUnreadable(new OperationCanceledException(cancellationToken));
    });

    /// <summary>An unavailable provider falls back to the same samples as a managed decode, even when the dictionary has the wrong colour space.</summary>
    /// <param name="cancellationToken">Cancels reading or decoding the JPEG.</param>
    [Test]
    public void DeclinedProviderKeepsManagedPixels(CancellationToken cancellationToken) => Gen.Byte.Sample(level =>
    {
        const int side = JpegTestEncoder.BlockSide;
        var codec = new DecliningCodec();
        var header = new ImageHeader(side, side, side, false, false, null, null, null);
        foreach (var channels in new[] { 1, PdfColorSpace.RgbComponents })
        {
            byte[] values = channels == 1 ? [level] : [level, 0x80, 0x80];
            var bytes = JpegTestEncoder.Encode(new(1, 1, channels, 1, 0), values);
            if (!JpegImageDecoder.TryReadInformation(bytes, out var info) || !JpegImageDecoder.TryReadFrame(bytes, out var frame, cancellationToken)
                || frame != info || frame.Components != channels || JpegImageDecoder.TryReadInformation([level], out _))
            {
                return false;
            }

            foreach (var space in new[] { null, PdfColorSpace.DeviceGray, PdfColorSpace.DeviceRgb })
            {
                var requested = header with { ColorSpace = space };
                var expected = JpegImageDecoder.Decode(requested, bytes, 1, null, 0, null, cancellationToken);
                var actual = JpegImageDecoder.Decode(requested, bytes, 1, null, 0, codec, cancellationToken);
                var native = JpegImageDecoder.Decode(requested, bytes, 1, null, 0, new SkiaPdfImageCodec(), cancellationToken);
                if (expected is null || actual is null || native is null || !expected.Pixels.SequenceEqual(actual.Pixels) || !actual.Pixels.SequenceEqual(native.Pixels))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>A two-channel file needs a matching two-colourant space; its two planes remain independent tints.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void TwoChannelsNeedTwoTints(CancellationToken cancellationToken) => Gen.Byte.Sample(level =>
    {
        const int side = JpegTestEncoder.BlockSide;
        const int tints = 2;
        var bytes = JpegTestEncoder.Encode(new(1, 1, tints, 0, 0), [level, (byte)~level]);
        var space = new DeviceNColorSpace(tints, new(PdfColorSpace.DeviceGray, null), false, ["A", "B"]);
        var header = new ImageHeader(side, side, side, false, false, space, null, null);
        var result = JpegImageDecoder.Decode(header, bytes, 0, null, 0, null, cancellationToken);
        var gray = byte.MaxValue - Math.Max(level, (byte)~level);
        return result is { UnsupportedCodec: PdfImageCodec.None } && result.Pixels[0] == gray && result.Pixels[^1] == byte.MaxValue
            && JpegImageDecoder.Decode(header with { ColorSpace = null }, bytes, 0, null, 0, null, cancellationToken)?.UnsupportedCodec == PdfImageCodec.Jpeg
            && JpegImageDecoder.Decode(header with { ColorSpace = PdfColorSpace.DeviceRgb }, bytes, 0, null, 0, null, cancellationToken)?.UnsupportedCodec == PdfImageCodec.Jpeg;
    });

    /// <summary>A colour key clears matching RGB samples before averaging, even with a native image codec installed.</summary>
    /// <param name="cancellationToken">Cancels image decoding.</param>
    [Test]
    public void ColorKeyAndMaskPrecedeBoxReduction(CancellationToken cancellationToken) => Gen.Byte.Sample(level =>
    {
        const int side = JpegTestEncoder.BlockSide;
        const byte chroma = 128;
        var data = JpegTestEncoder.Encode(new(1, 1, PdfColorSpace.RgbComponents, 1, 0), [level, chroma, chroma]);
        var header = new ImageHeader(side, side, side, false, false, PdfColorSpace.DeviceRgb, null, null);
        var codec = new SkiaPdfImageCodec();
        foreach (var levels in new[] { 0, 1 })
        {
            var keyed = header with { BoxLevels = levels, ColorKey = [0, byte.MaxValue, 0, byte.MaxValue, 0, byte.MaxValue] };
            var clear = JpegImageDecoder.Decode(keyed, data, 1, null, 0, codec, cancellationToken);
            if (clear is null || clear.Width != (side >> levels) || clear.Pixels.Length != clear.Width * clear.Width * sizeof(uint) || clear.Pixels.AsSpan().ContainsAnyExcept((byte)0))
            {
                return false;
            }
        }

        var reduced = header with { BoxLevels = 1, AlphaPlane = Enumerable.Repeat(level, side * side).ToArray() };
        var expected = JpegImageDecoder.Decode(reduced, data, 1, null, 0, null, cancellationToken);
        var actual = JpegImageDecoder.Decode(reduced, data, 1, null, 0, codec, cancellationToken);
        return actual is { IsBoxReduced: true } && expected is not null && actual.Pixels.SequenceEqual(expected.Pixels) && actual.Pixels[^1] == level;
    });

    /// <summary>Neutral YCCK and its explicit, untransformed CMYK equivalent decode to the same PDF colour.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void FourChannelTransformsAgree(CancellationToken cancellationToken) => Gen.Byte.Sample(level =>
    {
        const int side = JpegTestEncoder.BlockSide;
        const byte center = 128;
        var plain = JpegTestEncoder.Encode(new(1, 1, sizeof(uint), 0, 0), [(byte)~level, (byte)~level, (byte)~level, 0]);
        var automatic = JpegTestEncoder.Encode(new(1, 1, sizeof(uint), sizeof(ushort), 0), [level, center, center, 0]);
        var explicitTransform = JpegTestEncoder.Encode(new(1, 1, sizeof(uint), JpegTestEncoder.NoAdobe, 0), [level, center, center, 0]);
        var header = new ImageHeader(side, side, side, false, false, PdfColorSpace.DeviceCmyk, null, null);
        var reference = JpegImageDecoder.Decode(header, plain, 0, null, 0, null, cancellationToken);
        var first = JpegImageDecoder.Decode(header, automatic, JpegInfo.NoColorTransform, null, 0, null, cancellationToken);
        var second = JpegImageDecoder.Decode(header with { ColorSpace = null }, explicitTransform, 1, null, 0, null, cancellationToken);
        return reference is { UnsupportedCodec: PdfImageCodec.None } && first is not null && second is not null && reference.Pixels.Length == side * side * sizeof(uint)
            && reference.Pixels.SequenceEqual(first.Pixels) && reference.Pixels.SequenceEqual(second.Pixels);
    });

    /// <summary>Gray and neutral-chroma RGB JPEGs with and without a provider honour PDF decode ranges and JPEG dimensions.</summary>
    [Test]
    public void ProviderAndManagedAgreeOnNeutralBlocks() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (gray, invert, provider) =>
    {
        const int side = JpegTestEncoder.BlockSide;
        const int chroma = 128;
        var codec = provider ? new SkiaPdfImageCodec() : null;
        foreach (var channels in new[] { 1, PdfColorSpace.RgbComponents })
        {
            var space = PdfColorSpace.FromComponents(channels);
            var range = space.GetDefaultDecode(side);
            if (invert)
            {
                Array.Reverse(range);
            }

            var header = new ImageHeader(side, side, side, false, true, space, range, null);
            byte[] values = channels == 1 ? [gray] : [gray, chroma, chroma];
            var data = JpegTestEncoder.Encode(new(1, 1, channels, 1, 0), values);
            var expected = invert ? byte.MaxValue - gray : gray;
            foreach (var shape in new[] { header, header with { Width = 1 }, header with { Height = 1 } })
            {
                var image = JpegImageDecoder.Decode(shape, data, 1, null, 0, codec, CancellationToken.None);
                if (image is not { Width: side, Height: side, Interpolate: true, UnsupportedCodec: PdfImageCodec.None } || image.Pixels.Length != side * side * sizeof(uint))
                {
                    return false;
                }

                for (var at = 0; at < image.Pixels.Length; at += sizeof(uint))
                {
                    if (Math.Abs(image.Pixels[at] - expected) > 1 || Math.Abs(image.Pixels[at + 1] - expected) > 1
                        || Math.Abs(image.Pixels[at + sizeof(ushort)] - expected) > 1 || image.Pixels[at + 0x03] != byte.MaxValue)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    });

    /// <summary>A host that cannot decode the requested JPEG and leaves decoding to the library.</summary>
    private sealed class DecliningCodec : IPdfImageCodec
    {
        /// <inheritdoc/>
        public bool TryDecodeJpeg(ReadOnlySpan<byte> encoded, PdfImagePixelLayout layout, Span<byte> pixels) => false;

        /// <inheritdoc/>
        public byte[]? EncodeJpeg(ReadOnlySpan<byte> pixels, PdfImagePixelLayout layout, int quality) => null;

        /// <inheritdoc/>
        public bool Resample(ReadOnlySpan<byte> source, PdfImagePixelLayout layout, int width, int height, Span<byte> output) => false;
    }
}
