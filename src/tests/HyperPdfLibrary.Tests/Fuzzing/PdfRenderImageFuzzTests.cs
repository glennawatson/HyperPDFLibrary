// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Skia;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks pixel ownership, addressing and row padding on both drawing backends.</summary>
public sealed class PdfRenderImageFuzzTests
{
    /// <summary>The largest generated dimension.</summary>
    private const int MaxSide = 12;

    /// <summary>The bytes in a colour pixel.</summary>
    private const int Channels = 4;

    /// <summary>Copying colour and gray rows keeps the visible bytes and leaves padding alone.</summary>
    /// <param name="skia">Whether to use the Skia backend.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void RasterRowsRoundTrip(bool skia) =>
        Gen.Select(Gen.Int[1, MaxSide], Gen.Int[1, MaxSide], Gen.Byte, Gen.Bool).Sample((width, height, seed, padded) =>
        {
            var backend = Backend(skia);
            foreach (var format in Enum.GetValues<PdfImagePixelFormat>())
            {
                var layout = new PdfImagePixelLayout(width, height, format);
                var bytes = format == PdfImagePixelFormat.Gray8 ? 1 : Channels;
                var visible = width * bytes;
                var stride = visible + (padded ? 1 : 0);
                var expected = new byte[((height - 1) * stride) + visible];
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < visible; x++)
                    {
                        expected[(y * stride) + x] = bytes != 1 && x % bytes == bytes - 1 ? byte.MaxValue : (byte)(seed + x + y);
                    }
                }

                var input = (byte[])expected.Clone();
                using var image = backend.CreateImage(layout, input, stride);
                input.AsSpan().Clear();
                var actual = new byte[expected.Length];
                if (image.Width != width || image.Height != height || image.ImageId == 0 || image.PixelBytes != (long)visible * height
                    || !image.CopyPixels(layout, actual, stride) || !actual.AsSpan().SequenceEqual(expected))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Decoded gray and colour images copy or borrow the decoder storage as requested.</summary>
    /// <param name="skia">Whether to use the Skia backend.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void DecodedPixelsFollowTheirLayout(bool skia) => Gen.Select(Gen.Byte, Gen.Bool).Sample((value, pinned) =>
    {
        var backend = Backend(skia);
        var pixels = GC.AllocateArray<byte>(Channels, pinned);
        pixels.AsSpan().Fill(value);
        pixels[^1] = byte.MaxValue;
        var color = new PdfImageData(1, 1, pixels, false, false, PdfImageCodec.None) { IsPinned = pinned };
        var gray = new PdfImageData(1, 1, pixels, false, true, PdfImageCodec.None) { IsPinned = pinned, IsGray = true };
        var stencil = new PdfImageData(1, 1, pixels, true, false, PdfImageCodec.None) { IsPinned = pinned };
        using var colorImage = backend.CreateImage(color);
        using var grayImage = backend.CreateImage(gray);
        using var mask = backend.CreateImage(stencil);
        var output = new byte[Channels];
        return colorImage is not null && grayImage is not null && mask is not null && mask.PixelBytes == 1
            && colorImage.CopyPixels(new(1, 1, PdfImagePixelFormat.Bgra8888), output, Channels) && output.AsSpan().SequenceEqual(pixels)
            && grayImage.CopyPixels(new(1, 1, PdfImagePixelFormat.Gray8), output, 1) && output[0] == value
            && !color.IsStencilMask && !color.IsGray && !color.Interpolate && gray.Interpolate && gray.IsGray && stencil.IsStencilMask
            && color.UnsupportedCodec == PdfImageCodec.None && !color.IsBoxReduced;
    });

    /// <summary>Invalid dimensions, short decoder buffers and incomplete destination rows are rejected.</summary>
    /// <param name="skia">Whether to use the Skia backend.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void InvalidRowsAreRejected(bool skia) => Gen.Int[1, MaxSide].Sample(side =>
    {
        var backend = Backend(skia);
        var layout = new PdfImagePixelLayout(side, side, PdfImagePixelFormat.Bgra8888);
        var stride = Channels * side;
        var output = new byte[stride * side];
        using var image = backend.CreateImage(layout, output, stride);
        using var shortImage = backend.CreateImage(new(side, side, output[..^1], false, false, PdfImageCodec.None));
        using var zeroWidth = backend.CreateImage(new(0, side, output, false, false, PdfImageCodec.None));
        using var zeroHeight = backend.CreateImage(new(side, 0, output, false, false, PdfImageCodec.None));
        return shortImage is null && zeroWidth is null && zeroHeight is null
            && !image.CopyPixels(layout with { Width = 0 }, output, stride) && !image.CopyPixels(layout with { Height = 0 }, output, stride)
            && !image.CopyPixels(layout, output, stride - 1) && !image.CopyPixels(layout, output.AsSpan()[..^1], stride);
    });

    /// <summary>Creates a drawing backend with its normal registration.</summary>
    /// <param name="skia">Whether to use Skia.</param>
    /// <returns>The registered backend.</returns>
    private static IPdfRenderBackend Backend(bool skia)
    {
        var registration = new PdfRenderBackendRegistration();
        return (skia ? registration.UseSkia() : registration.UseManaged()).Backend!;
    }
}
