// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks exported image files against their independently decoded sample values.</summary>
public sealed class PdfRasterFilesFuzzTests
{
    /// <summary>How many images to encode in each format.</summary>
    private const int Samples = 10;

    /// <summary>Invalid formats and short pixel storage are rejected as arguments, even for very large image dimensions.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task InvalidFormatAndShortPixelsAreRejected() =>
        Gen.Select(Gen.Byte, Gen.OneOf(1, int.MaxValue)).SampleAsync(
            static async (value, width) =>
            {
                var raster = new PdfRasterImage(PdfRasterFormat.Gray8, 1, 1, new byte[] { value });
                var format = (PdfRasterFileFormat)(-1 - value);
                await Assert.That(() => PdfRasterFiles.GetExtension(format)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => PdfRasterFiles.Encode(raster, format, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => RasterSamples.From(raster with { Format = (PdfRasterFormat)(-1) })).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => PdfRasterFiles.FromPremultipliedBgra([], width, width)).Throws<ArgumentException>();
                await Assert.That(() => PdfRasterFiles.EncodePremultipliedBgra([], 1, width, RasterSamples.RgbaChannels, CancellationToken.None)).Throws<ArgumentException>();
            },
            iter: Samples);

    /// <summary>Uniform grey and RGB images have the same decoded colours in all eight formats.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task EncodedColoursSurviveFileRoundTrip(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            async (value, grey) =>
            {
                var raster = grey ? new PdfRasterImage(PdfRasterFormat.Gray8, 1, 1, new byte[] { value }) : new PdfRasterImage(PdfRasterFormat.Rgb24, 1, 1, new byte[] { value, value, value });
                foreach (var format in Enum.GetValues<PdfRasterFileFormat>())
                {
                    await using var output = new MemoryStream();
                    await PdfRasterFiles.EncodeAsync(raster, format, output, cancellationToken);
                    var bytes = output.ToArray();
                    await Assert.That(bytes.AsSpan().SequenceEqual(PdfRasterFiles.Encode(raster, format, cancellationToken))).IsTrue();
                    await Assert.That(PdfRasterFiles.GetExtension(format)).IsNotEmpty();
                    var decoded = ImageDecoders.Load(bytes, cancellationToken);
                    await Assert.That(decoded.Size.Width).IsEqualTo(1);
                    await Assert.That(decoded.Size.Height).IsEqualTo(1);
                    var pixels = decoded.Pixels.ToArray();
                    await Assert.That(pixels[^1]).IsEqualTo(byte.MaxValue);
                    foreach (var channel in pixels[..^1])
                    {
                        await Assert.That(Math.Abs(channel - value)).IsLessThanOrEqualTo(format == PdfRasterFileFormat.Jpeg ? 1 : 0);
                    }
                }
            },
            iter: Samples);

    /// <summary>Direct PNG export ignores row padding and unpremultiplies only nonopaque, nonzero-alpha samples.</summary>
    [Test]
    public void PaddedRowsAndPackedRowsAgree() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (value, alpha) =>
        {
            var channel = Math.Min(value, alpha);
            byte[] packed = [channel, channel, channel, alpha, value, value, value, byte.MaxValue];
            byte[] padded = [channel, channel, channel, alpha, value, value, value, value, value, byte.MaxValue, value, value];
            const int Height = 2;
            const int Stride = 6;
            var straight = PdfRasterFiles.FromPremultipliedBgra(packed, 1, Height);
            var first = ImageDecoders.Load(PdfRasterFiles.Encode(straight, PdfRasterFileFormat.Png, CancellationToken.None), CancellationToken.None);
            var second = ImageDecoders.Load(PdfRasterFiles.EncodePremultipliedBgra(padded, 1, Height, Stride, CancellationToken.None), CancellationToken.None);
            return first.Pixels.Span.SequenceEqual(second.Pixels.Span);
        });
}
