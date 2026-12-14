// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images.Jpeg;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks pixel layout, resizing and JPEG conversion using independently generated planes.</summary>
public sealed class ImagePixelsFuzzTests
{
    /// <summary>The number of channels in an RGB sample.</summary>
    private const int Rgb = 3;

    /// <summary>The length of one side of a JPEG sample tile.</summary>
    private const int Side = 8;

    /// <summary>The highest quality supported by the JPEG encoder.</summary>
    private const int Quality = 100;

    /// <summary>The allowed integer rounding in a JPEG colour transform.</summary>
    private const int Tolerance = 3;

    /// <summary>The number of damaged JPEGs.</summary>
    private const int DamageSamples = 3000;

    /// <summary>The offset of the height in a frame header, from its marker.</summary>
    private const int FrameSizeStart = 5;

    /// <summary>The offset after the width in a frame header, from its marker.</summary>
    private const int FrameSizeEnd = 9;

    /// <summary>The marker of a baseline frame header.</summary>
    private static readonly byte[] FrameMarker = [0xFF, 0xC0];

    /// <summary>Packing and unpacking preserve each channel and set padding opaque rather than copying adjacent pixels.</summary>
    [Test]
    public void SampleLayoutMatchesIndividualPixels() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (bytes, grey) =>
        {
            var channels = grey ? 1 : Rgb;
            var count = bytes.Length / channels;
            var stride = ImagePixels.PixelBytes(channels);
            var packed = default(PooledBuffer);
            var pixels = default(PooledBuffer);
            try
            {
                ImagePixels.FromSamples(bytes, channels, count, ref pixels);
                ImagePixels.ToSamples(pixels.WrittenSpan, channels, count, ref packed);
                for (var i = 0; i < count; i++)
                {
                    var pixel = pixels.WrittenSpan.Slice(i * stride, stride);
                    if (!pixel[..channels].SequenceEqual(bytes.AsSpan(i * channels, channels)) || (!grey && pixel[^1] != byte.MaxValue))
                    {
                        return false;
                    }
                }

                return pixels.Length == count * stride && packed.WrittenSpan.SequenceEqual(bytes.AsSpan(0, count * channels))
                    && ImagePixels.WidenVectors(bytes, [], count, false) == 0 && ImagePixels.NarrowVectors(pixels.WrittenSpan, [], count, false) == 0;
            }
            finally
            {
                pixels.Dispose();
                packed.Dispose();
            }
        });

    /// <summary>A host resampler is used only for a size change, and its refusal is passed on with nothing written.</summary>
    [Test]
    public void HostResamplingFollowsTheCodec() =>
        Gen.Select(Gen.Int[1, Side], Gen.Int[1, Side], Gen.Bool, Gen.Bool).Sample(static (width, height, refuses, resized) =>
        {
            var codec = new ConstantCodec(!refuses);
            var source = new byte[width * height];
            var targetWidth = resized ? width + 1 : width;
            var output = default(PooledBuffer);
            try
            {
                var resampled = ImagePixels.HostResample(codec, source, new(width, height, 1), targetWidth, height, ref output);
                var written = !resized || !refuses ? targetWidth * height : 0;
                return resampled == (!resized || !refuses) && output.Length == written;
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>A constant image remains constant when scaled, whether either dimension grows, shrinks or stays fixed.</summary>
    /// <param name="cancellationToken">Cancels resampling.</param>
    [Test]
    public void ConstantImageSurvivesResampling(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, Side], Gen.Int[1, Side], Gen.Byte, Gen.Bool).Sample((width, height, level, grey) =>
        {
            var channels = grey ? 1 : Rgb;
            var stride = ImagePixels.PixelBytes(channels);
            var source = Enumerable.Repeat(level, Side * Side * stride).ToArray();
            var result = default(PooledBuffer);
            try
            {
                var scaled = ImagePixels.Downsample(null, source, new(width, height, channels), height, width, ref result, cancellationToken);
                for (var pixel = 0; pixel < width * height; pixel++)
                {
                    if (result.WrittenSpan.Slice(pixel * stride, channels).IndexOfAnyExcept(level) >= 0)
                    {
                        return false;
                    }
                }

                return scaled && result.Length == width * height * stride;
            }
            finally
            {
                result.Dispose();
            }
        });

    /// <summary>A damaged JPEG, including one claiming far more pixels than its data holds, is refused or decoded, never thrown from.</summary>
    /// <param name="cancellationToken">Cancels JPEG coding.</param>
    [Test]
    public void DamagedJpegsAreRefused(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        var source = Enumerable.Range(0, Side * Side).Select(static i => (byte)i).ToArray();
        ImagePixels.EncodeJpeg(source, new(Side, Side, 1), new(Quality, 0), JpegChromaSubsampling.Yuv444, writer, cancellationToken);
        var jpeg = writer.WrittenSpan.ToArray();
        var change = Gen.Select(Gen.Int[0, jpeg.Length - 1], Gen.Byte);
        var damage = Gen.Select(change.Array[0, Rgb], Gen.Int[0, jpeg.Length], Gen.Bool, Gen.Bool);
        damage.Sample(
            (changes, length, truncated, huge) =>
            {
                var damaged = jpeg[..(truncated ? length : jpeg.Length)];
                foreach (var (at, value) in changes)
                {
                    if (at < damaged.Length)
                    {
                        damaged[at] = value;
                    }
                }

                // The frame header's height and width follow its marker, length and precision.
                var frame = damaged.AsSpan().IndexOf(FrameMarker);
                if (huge && frame >= 0 && frame + FrameSizeEnd <= damaged.Length)
                {
                    damaged.AsSpan(frame + FrameSizeStart, FrameSizeEnd - FrameSizeStart).Fill(byte.MaxValue);
                }

                var output = default(PooledBuffer);
                try
                {
                    return !ImagePixels.TryDecodeJpeg(damaged, 1, ref output, out var size, cancellationToken) || output.Length == size.Width * size.Height;
                }
                finally
                {
                    output.Dispose();
                }
            },
            iter: DamageSamples);
    }

    /// <summary>Independent colour planes keep their order through JPEG. A decoder expecting the wrong channel count refuses the image.</summary>
    /// <param name="cancellationToken">Cancels JPEG coding.</param>
    [Test]
    public void ConstantPlanesRetainTheirColors(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Bool).Sample((red, green, blue, grey) =>
        {
            byte[] pixel = grey ? [red] : [red, green, blue, byte.MaxValue];
            var channels = grey ? 1 : Rgb;
            var size = new PixelSize(Side, Side, channels);
            var bytes = Enumerable.Range(0, Side * Side).SelectMany(_ => pixel).ToArray();
            var jpeg = new ArrayBufferWriter<byte>();
            ImagePixels.EncodeJpeg(bytes, size, new(Quality, 0), JpegChromaSubsampling.Yuv444, jpeg, cancellationToken);
            var output = default(PooledBuffer);
            try
            {
                if (ImagePixels.TryDecodeJpeg([], channels, ref output, out _, cancellationToken)
                    || ImagePixels.TryDecodeJpeg(jpeg.WrittenSpan, grey ? Rgb : 1, ref output, out _, cancellationToken)
                    || !ImagePixels.TryDecodeJpeg(jpeg.WrittenSpan, channels, ref output, out var decoded, cancellationToken) || size != decoded || output.Length != bytes.Length)
                {
                    return false;
                }

                for (var index = 0; index < output.Length; index++)
                {
                    if (Math.Abs(bytes[index] - output.WrittenSpan[index]) > Tolerance)
                    {
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>A resampler that fills its output with one value, or refuses.</summary>
    /// <param name="succeeds">Whether resampling succeeds.</param>
    private sealed class ConstantCodec(bool succeeds) : IPdfImageCodec
    {
        /// <inheritdoc/>
        public bool TryDecodeJpeg(ReadOnlySpan<byte> encoded, PdfImagePixelLayout layout, Span<byte> pixels) => false;

        /// <inheritdoc/>
        public byte[]? EncodeJpeg(ReadOnlySpan<byte> pixels, PdfImagePixelLayout layout, int quality) => null;

        /// <inheritdoc/>
        public bool Resample(ReadOnlySpan<byte> source, PdfImagePixelLayout layout, int width, int height, Span<byte> output)
        {
            output.Fill(byte.MaxValue);
            return succeeds;
        }
    }
}
