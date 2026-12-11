// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Optimizing;

/// <summary>Tests the optimizer's resizing with and without a host resampler, and its grey JPEG round trip.</summary>
public sealed class ImagePixelsResampleTests
{
    /// <summary>The side of the square source image.</summary>
    private const int SourceSide = 8;

    /// <summary>A target side less than half the source, so the host gets a box-averaged image first.</summary>
    private const int SmallSide = 3;

    /// <summary>The side the box average leaves before the host resizes: the source halved.</summary>
    private const int ReducedSide = 4;

    /// <summary>The source width of the upscale case.</summary>
    private const int NarrowWidth = 2;

    /// <summary>The target width of the upscale case.</summary>
    private const int WideWidth = 4;

    /// <summary>The bright end of the upscale case.</summary>
    private const byte Bright = 200;

    /// <summary>The side of the grey JPEG.</summary>
    private const int JpegSide = 16;

    /// <summary>The JPEG quality.</summary>
    private const int JpegQuality = 90;

    /// <summary>The grey of the JPEG.</summary>
    private const byte JpegGray = 120;

    /// <summary>How far a decoded JPEG sample may stray from a flat grey.</summary>
    private const int JpegTolerance = 2;

    /// <summary>Verifies that a larger target without a host codec is resized from the source, keeping the ends' values.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UpscalesWithoutACodec()
    {
        var (resized, pixels) = Resize(null, [0, Bright], new(NarrowWidth, 1, 1), WideWidth, 1);

        await Assert.That(resized).IsTrue();
        await Assert.That(pixels.Length).IsEqualTo(WideWidth);
        await Assert.That(pixels[0]).IsEqualTo((byte)0);
        await Assert.That(pixels[^1]).IsEqualTo(Bright);
    }

    /// <summary>Verifies that a host resampler gets the box-averaged image, not the full source, when the target is less than half.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HostResamplerGetsTheBoxAverage()
    {
        var codec = new RecordingCodec();
        var (resized, pixels) = Resize(codec, new byte[SourceSide * SourceSide], new(SourceSide, SourceSide, 1), SmallSide, SmallSide);

        await Assert.That(resized).IsTrue();
        await Assert.That(pixels.Length).IsEqualTo(SmallSide * SmallSide);
        await Assert.That(codec.Source).IsEqualTo(new(ReducedSide, ReducedSide, PdfImagePixelFormat.Gray8));
    }

    /// <summary>Verifies that a grey JPEG the optimizer writes reads back as one grey sample per pixel.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GrayJpegRoundTrips()
    {
        var gray = Enumerable.Repeat(JpegGray, JpegSide * JpegSide).ToArray();
        var jpeg = new ArrayBufferWriter<byte>();
        ImagePixels.EncodeJpeg(gray, new(JpegSide, JpegSide, 1), new(JpegQuality, 0), JpegChromaSubsampling.Yuv444, jpeg, CancellationToken.None);

        var (decoded, size, samples) = DecodeGrayJpeg(jpeg.WrittenSpan.ToArray());

        await Assert.That(decoded).IsTrue();
        await Assert.That(size).IsEqualTo(new(JpegSide, JpegSide, 1));
        await Assert.That(samples.Length).IsEqualTo(gray.Length);
        await Assert.That(Array.TrueForAll(samples, static sample => Math.Abs(sample - JpegGray) <= JpegTolerance)).IsTrue();
    }

    /// <summary>Decodes a JPEG as grey pixels.</summary>
    /// <param name="jpeg">The JPEG.</param>
    /// <returns>Whether it decoded, its size, and its samples.</returns>
    private static (bool Decoded, PixelSize Size, byte[] Samples) DecodeGrayJpeg(byte[] jpeg)
    {
        var pixels = default(PooledBuffer);
        try
        {
            var decoded = ImagePixels.TryDecodeJpeg(jpeg, 1, ref pixels, out var size, CancellationToken.None);
            return (decoded, size, pixels.WrittenSpan.ToArray());
        }
        finally
        {
            pixels.Dispose();
        }
    }

    /// <summary>Runs one resize.</summary>
    /// <param name="codec">The host codec, or <see langword="null"/>.</param>
    /// <param name="source">The source pixels.</param>
    /// <param name="size">The source size and layout.</param>
    /// <param name="width">The target width.</param>
    /// <param name="height">The target height.</param>
    /// <returns>Whether the resize ran, and its pixels.</returns>
    private static (bool Resized, byte[] Pixels) Resize(IPdfImageCodec? codec, byte[] source, PixelSize size, int width, int height)
    {
        var output = default(PooledBuffer);
        try
        {
            var resized = ImagePixels.Downsample(codec, source, size, width, height, ref output, CancellationToken.None);
            return (resized, output.WrittenSpan.ToArray());
        }
        finally
        {
            output.Dispose();
        }
    }

    /// <summary>A host codec that records the image it is asked to resize and fills the output with zeros.</summary>
    private sealed class RecordingCodec : IPdfImageCodec
    {
        /// <summary>Gets the layout of the last image resized.</summary>
        public PdfImagePixelLayout Source { get; private set; }

        /// <inheritdoc/>
        public bool TryDecodeJpeg(ReadOnlySpan<byte> encoded, PdfImagePixelLayout layout, Span<byte> pixels) => false;

        /// <inheritdoc/>
        public byte[]? EncodeJpeg(ReadOnlySpan<byte> pixels, PdfImagePixelLayout layout, int quality) => null;

        /// <inheritdoc/>
        public bool Resample(ReadOnlySpan<byte> source, PdfImagePixelLayout layout, int width, int height, Span<byte> output)
        {
            Source = layout;
            output.Clear();
            return true;
        }
    }
}
