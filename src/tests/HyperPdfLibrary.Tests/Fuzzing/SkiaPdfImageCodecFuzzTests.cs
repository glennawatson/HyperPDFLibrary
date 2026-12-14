// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Skia.Images;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks native JPEG and resampling results for tightly packed managed pixel rows.</summary>
public sealed class SkiaPdfImageCodecFuzzTests
{
    /// <summary>The bytes per opaque colour pixel.</summary>
    private const int Channels = 4;

    /// <summary>The largest generated square's side.</summary>
    private const int MaxSide = 16;

    /// <summary>The highest requested JPEG quality.</summary>
    private const int BestQuality = 100;

    /// <summary>Flat gray pixels round trip at the highest quality and survive a change of scale.</summary>
    [Test]
    public void FlatImagesKeepTheirIntensity() =>
        Gen.Select(Gen.Byte, Gen.Int[1, MaxSide], Gen.Enum<PdfImagePixelFormat>()).Sample(static (gray, side, format) =>
        {
            var codec = new SkiaPdfImageCodec();
            var layout = new PdfImagePixelLayout(side, side, format);
            var bytes = format == PdfImagePixelFormat.Gray8 ? 1 : Channels;
            var pixels = new byte[side * side * bytes];
            pixels.AsSpan().Fill(gray);
            if (bytes == Channels)
            {
                for (var i = Channels - 1; i < pixels.Length; i += Channels)
                {
                    pixels[i] = byte.MaxValue;
                }
            }

            var encoded = codec.EncodeJpeg(pixels, layout, BestQuality);
            var decoded = new byte[pixels.Length];
            var sample = new byte[bytes];
            return encoded is { Length: > 0 } && codec.TryDecodeJpeg(encoded, layout, decoded) && Math.Abs(decoded[0] - gray) <= 1
                && codec.Resample(pixels, layout, 1, 1, sample) && Math.Abs(sample[0] - gray) <= 1;
        });

    /// <summary>Mismatched dimensions, short buffers and unknown layouts cannot return a successful decode.</summary>
    [Test]
    public void InvalidLayoutsAreRejected() => Gen.Select(Gen.Byte, Gen.Int[1, MaxSide]).Sample(static (value, side) =>
    {
        var codec = new SkiaPdfImageCodec();
        var layout = new PdfImagePixelLayout(1, side, PdfImagePixelFormat.Gray8);
        var pixels = new byte[side];
        pixels.AsSpan().Fill(value);
        var encoded = codec.EncodeJpeg(pixels, layout, 1);
        var larger = new byte[(side + 1) * Channels];
        return encoded is not null && !codec.TryDecodeJpeg(encoded, layout with { Width = 1 + 1 }, larger)
            && !codec.TryDecodeJpeg(encoded, layout with { Height = side + 1 }, larger)
            && !codec.TryDecodeJpeg([value], layout, pixels) && !codec.TryDecodeJpeg(encoded, layout, [])
            && !codec.Resample([], layout, 1, 1, larger) && !codec.Resample(pixels, layout, 0, 1, larger)
            && codec.EncodeJpeg(pixels, layout with { Height = 0 }, value) is null
            && codec.EncodeJpeg(pixels, layout with { Format = (PdfImagePixelFormat)(-1) }, value) is null;
    });

    /// <summary>Only success and incomplete input indicate the codec returned usable pixels.</summary>
    [Test]
    public void OnlyCompleteAndPartialDecodesSupplyPixels() => Gen.Enum<SKCodecResult>().Sample(static status =>
        SkiaPdfImageCodec.HasUsablePixels(status) == (status is SKCodecResult.Success or SKCodecResult.IncompleteInput));

    /// <summary>JPEG has a finite dimension field even when the managed gray buffer fits.</summary>
    [Test]
    public void JpegRefusesUnrepresentableDimensions() => Gen.Byte.Sample(static gray =>
    {
        var pixels = new byte[ushort.MaxValue + 1];
        pixels.AsSpan().Fill(gray);
        return new SkiaPdfImageCodec().EncodeJpeg(pixels, new(pixels.Length, 1, PdfImagePixelFormat.Gray8), BestQuality) is null;
    });
}
