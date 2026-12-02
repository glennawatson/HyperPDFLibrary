// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Graphics.Images.Jpeg;

namespace HyperPdfLibrary.Tests;

/// <summary>Reads pixels and builds image fixtures without a drawing surface.</summary>
internal static class RasterTestPixels
{
    /// <summary>The bytes in an RGB pixel.</summary>
    private const int RgbBytes = 3;

    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int BgraBytes = 4;

    /// <summary>The offset of blue in an RGB pixel and red in a BGRA pixel.</summary>
    private const int ThirdChannel = 2;

    /// <summary>Reads a straight-alpha pixel from a decoded image.</summary>
    /// <param name="image">The image.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row from the top.</param>
    /// <returns>The pixel channels.</returns>
    /// <exception cref="ArgumentException">The layout is not grey, RGB or BGRA.</exception>
    internal static Pixel At(PdfRasterImage image, int x, int y)
    {
        var row = image.Pixels.Span.Slice(y * image.RowBytes, image.RowBytes);
        return image.Format switch
        {
            PdfRasterFormat.Gray8 => new(row[x], row[x], row[x], byte.MaxValue),
            PdfRasterFormat.Rgb24 => ReadRgb(row[(x * RgbBytes)..]),
            PdfRasterFormat.Bgra32 => ReadBgra(row[(x * BgraBytes)..]),
            _ => throw new ArgumentException("Expected a grey, RGB or BGRA image.", nameof(image)),
        };
    }

    /// <summary>Decodes an opaque JPEG for a round-trip test.</summary>
    /// <param name="file">The JPEG bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The grey or RGB pixels.</returns>
    /// <exception cref="InvalidDataException">The JPEG is invalid or is not grey or RGB.</exception>
    internal static PdfRasterImage DecodeJpeg(ReadOnlySpan<byte> file, CancellationToken cancellationToken)
    {
        if (!JpegMarkers.TryReadInfo(file, out var info) || info.Components is not (1 or RgbBytes))
        {
            throw new InvalidDataException("The test JPEG does not have grey or RGB samples.");
        }

        var pixels = new byte[info.Width * info.Height * info.Components];
        if (!JpegDecoder.TryDecode(file, info.UsesColorTransform(JpegInfo.NoColorTransform), pixels, cancellationToken))
        {
            throw new InvalidDataException("The test JPEG could not be decoded.");
        }

        return new(info.Components == 1 ? PdfRasterFormat.Gray8 : PdfRasterFormat.Rgb24, info.Width, info.Height, pixels);
    }

    /// <summary>Encodes one solid RGB colour as a JPEG fixture.</summary>
    /// <param name="side">The length of a side in pixels.</param>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <param name="quality">The JPEG quality.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The JPEG bytes.</returns>
    internal static byte[] SolidJpeg(int side, byte red, byte green, byte blue, int quality, CancellationToken cancellationToken)
    {
        var pixels = new byte[side * side * RgbBytes];
        for (var i = 0; i < pixels.Length; i += RgbBytes)
        {
            pixels[i] = red;
            pixels[i + 1] = green;
            pixels[i + ThirdChannel] = blue;
        }

        return PdfJpegEncoder.Encode(new(PdfRasterFormat.Rgb24, side, side, pixels), new() { Quality = quality }, cancellationToken);
    }

    /// <summary>Reads an opaque packed RGB pixel.</summary>
    /// <param name="pixel">The source bytes.</param>
    /// <returns>The pixel channels.</returns>
    private static Pixel ReadRgb(ReadOnlySpan<byte> pixel) => new(pixel[0], pixel[1], pixel[ThirdChannel], byte.MaxValue);

    /// <summary>Reads a packed BGRA pixel.</summary>
    /// <param name="pixel">The source bytes.</param>
    /// <returns>The pixel channels.</returns>
    private static Pixel ReadBgra(ReadOnlySpan<byte> pixel) => new(pixel[ThirdChannel], pixel[1], pixel[0], pixel[BgraBytes - 1]);

    /// <summary>The straight-alpha channels of a pixel.</summary>
    /// <param name="Red">The red channel.</param>
    /// <param name="Green">The green channel.</param>
    /// <param name="Blue">The blue channel.</param>
    /// <param name="Alpha">The alpha channel.</param>
    internal readonly record struct Pixel(byte Red, byte Green, byte Blue, byte Alpha);
}
