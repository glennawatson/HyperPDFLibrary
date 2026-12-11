// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.ImageFiles;
using TUnit.Assertions.Enums;

namespace HyperPdfLibrary.Tests.Export;

/// <summary>Checks the picture files written from raster images.</summary>
public sealed class PdfRasterFilesTests
{
    /// <summary>The width of the test image in pixels.</summary>
    private const int Width = 3;

    /// <summary>The height of the test image in pixels.</summary>
    private const int Height = 2;

    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int Bgra = 4;

    /// <summary>The bytes in an RGB pixel.</summary>
    private const int Rgb = 3;

    /// <summary>The red of the first pixel.</summary>
    private const byte Red = 200;

    /// <summary>The green of the first pixel.</summary>
    private const byte Green = 100;

    /// <summary>The blue of the first pixel.</summary>
    private const byte Blue = 50;

    /// <summary>The alpha of the first pixel.</summary>
    private const byte Alpha = 128;

    /// <summary>The premultiplied red of a half transparent pixel.</summary>
    private const byte HalfRed = 100;

    /// <summary>The offset of the second sample in a pixel.</summary>
    private const int GreenAt = 1;

    /// <summary>The offset of the third sample in a pixel: blue in BGRA order, and where red sits in a BGRA pixel.</summary>
    private const int BlueAt = 2;

    /// <summary>The offset of the alpha sample in a pixel.</summary>
    private const int AlphaAt = 3;

    /// <summary>The divisor that halves a number.</summary>
    private const int Halve = 2;

    /// <summary>The most a JPEG sample may differ from the original.</summary>
    private const int JpegTolerance = 12;

    /// <summary>The white a transparent pixel is placed over.</summary>
    private const byte White = 255;

    /// <summary>The first row of the one-bit test image: white, black, white.</summary>
    private const byte BilevelTop = 0b1010_0000;

    /// <summary>The second row of the one-bit test image: black, white, black.</summary>
    private const byte BilevelBottom = 0b0100_0000;

    /// <summary>The grey levels of the grey test image, top row first.</summary>
    private static readonly byte[] GreyLevels = [0, Blue, Green, Red, Alpha, White];

    /// <summary>The packed rows of the one-bit test image.</summary>
    private static readonly byte[] BilevelRows = [BilevelTop, BilevelBottom];

    /// <summary>The levels the one-bit test image decodes to, top row first.</summary>
    private static readonly byte[] BilevelLevels = [White, 0, White, 0, White, 0];

    /// <summary>Gets the test image: three pixels across and two down, with the first pixel half transparent.</summary>
    private static PdfRasterImage Image => new(PdfRasterFormat.Bgra32, Width, Height, CreatePixels());

    /// <summary>A PNG file decodes to the same pixels.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PngKeepsEveryPixel()
    {
        var file = PdfRasterFiles.Encode(Image, PdfRasterFileFormat.Png, CancellationToken.None);

        var bitmap = PdfImageFiles.Decode(file, CancellationToken.None);
        await Assert.That(bitmap.Width).IsEqualTo(Width);
        await Assert.That(bitmap.Height).IsEqualTo(Height);
        var unpremultiplied = RasterTestPixels.At(bitmap, 0, 0);
        await Assert.That(Math.Abs(unpremultiplied.Red - Red)).IsLessThanOrEqualTo(1);
        await Assert.That(unpremultiplied.Alpha).IsEqualTo(Alpha);
    }

    /// <summary>Direct PNG encoding reads padded rows without copying the padding or losing alpha.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PremultipliedPngReadsPaddedRows()
    {
        byte[] pixels = [Blue / Halve, Green / Halve, HalfRed, Alpha, 0, Blue, Green, Red, White];
        const int stride = Bgra + 1;

        var file = PdfRasterFiles.EncodePremultipliedBgra(pixels, 1, Height, stride, CancellationToken.None);

        var bitmap = PdfImageFiles.Decode(file, CancellationToken.None);
        await Assert.That(bitmap.Width).IsEqualTo(1);
        await Assert.That(bitmap.Height).IsEqualTo(Height);
        var top = RasterTestPixels.At(bitmap, 0, 0);
        var bottom = RasterTestPixels.At(bitmap, 0, 1);
        await Assert.That(Math.Abs(top.Red - Red)).IsLessThanOrEqualTo(1);
        await Assert.That(top.Alpha).IsEqualTo(Alpha);
        await Assert.That(bottom.Red).IsEqualTo(Red);
        await Assert.That(bottom.Green).IsEqualTo(Green);
        await Assert.That(bottom.Blue).IsEqualTo(Blue);
        await Assert.That(bottom.Alpha).IsEqualTo(White);
    }

    /// <summary>Verifies that a lossless format with alpha decodes through HyperCodecs to the exact straight-alpha pixels.</summary>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PdfRasterFileFormat.Tiff)]
    [Arguments(PdfRasterFileFormat.Bmp)]
    [Arguments(PdfRasterFileFormat.Pam)]
    [Arguments(PdfRasterFileFormat.Tga)]
    [Arguments(PdfRasterFileFormat.Psd)]
    public async Task LosslessFormatsKeepEveryStraightPixel(PdfRasterFileFormat format, CancellationToken cancellationToken)
    {
        var file = PdfRasterFiles.Encode(Image, format, cancellationToken);

        var decoded = ImageDecoders.Load(file, cancellationToken);
        await Assert.That(decoded.Size.Width).IsEqualTo(Width);
        await Assert.That(decoded.Size.Height).IsEqualTo(Height);
        await Assert.That(decoded.Pixels.ToArray()).IsEquivalentTo(StraightRgba(), CollectionOrdering.Matching);
    }

    /// <summary>Verifies that grey and one-bit images reach the HyperCodecs writers as equal red, green and blue samples.</summary>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PdfRasterFileFormat.Tiff)]
    [Arguments(PdfRasterFileFormat.Bmp)]
    [Arguments(PdfRasterFileFormat.Pnm)]
    [Arguments(PdfRasterFileFormat.Pam)]
    [Arguments(PdfRasterFileFormat.Tga)]
    [Arguments(PdfRasterFileFormat.Psd)]
    public async Task GreyAndBilevelImagesKeepTheirLevels(PdfRasterFileFormat format, CancellationToken cancellationToken)
    {
        var levels = GreyLevels;
        var bits = BilevelLevels;
        var grey = new PdfRasterImage(PdfRasterFormat.Gray8, Width, Height, levels.ToArray());
        var bilevel = new PdfRasterImage(PdfRasterFormat.Bilevel1, Width, Height, BilevelRows.ToArray());

        var greyPixels = ImageDecoders.Load(PdfRasterFiles.Encode(grey, format, cancellationToken), cancellationToken).Pixels.ToArray();
        var bilevelPixels = ImageDecoders.Load(PdfRasterFiles.Encode(bilevel, format, cancellationToken), cancellationToken).Pixels.ToArray();

        for (var i = 0; i < levels.Length; i++)
        {
            var at = i * Bgra;
            await Assert.That(greyPixels[at..(at + Rgb)]).IsEquivalentTo([levels[i], levels[i], levels[i]], CollectionOrdering.Matching);
            await Assert.That(greyPixels[at + AlphaAt]).IsEqualTo(White);
            await Assert.That(bilevelPixels[at..(at + Rgb)]).IsEquivalentTo([bits[i], bits[i], bits[i]], CollectionOrdering.Matching);
        }
    }

    /// <summary>A JPEG decodes close to the original, with the transparent pixel placed over white.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task JpegDecodesCloseToTheOriginal()
    {
        var file = PdfRasterFiles.Encode(Image, PdfRasterFileFormat.Jpeg, CancellationToken.None);

        var bitmap = RasterTestPixels.DecodeJpeg(file, CancellationToken.None);
        await Assert.That(bitmap.Width).IsEqualTo(Width);
        var opaque = RasterTestPixels.At(bitmap, 1, 1);
        await Assert.That(Math.Abs(opaque.Red - Red)).IsLessThan(JpegTolerance);
    }

    /// <summary>A PNM file has the colour header, then the opaque pixels, with the half transparent pixel placed over white.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PnmPlacesTransparencyOverWhite()
    {
        var file = PdfRasterFiles.Encode(Image, PdfRasterFileFormat.Pnm, CancellationToken.None);

        var header = "P6\n3 2\n255\n"u8.ToArray();
        await Assert.That(file[..header.Length]).IsEquivalentTo(header, CollectionOrdering.Matching);
        await Assert.That(file.Length).IsEqualTo(header.Length + (Width * Height * Rgb));
        const byte expectedRed = ((Red * Alpha) + (White * (White - Alpha)) + (White / Halve)) / White;
        await Assert.That(file[header.Length]).IsEqualTo(expectedRed);
    }

    /// <summary>Premultiplied renderer pixels are divided by their alpha.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PremultipliedPixelsBecomeStraight()
    {
        byte[] premultiplied = [Blue / Halve, Green / Halve, HalfRed, Alpha];

        var image = PdfRasterFiles.FromPremultipliedBgra(premultiplied, 1, 1);

        var pixels = image.Pixels.ToArray();
        await Assert.That(image.Format).IsEqualTo(PdfRasterFormat.Bgra32);
        await Assert.That(Math.Abs(pixels[BlueAt] - Red)).IsLessThanOrEqualTo(1);
        await Assert.That(pixels[AlphaAt]).IsEqualTo(Alpha);
    }

    /// <summary>The asynchronous form writes the same bytes as the synchronous one.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task AsyncWritesTheSameBytes()
    {
        await using var stream = new MemoryStream();

        await PdfRasterFiles.EncodeAsync(Image, PdfRasterFileFormat.Tga, stream, CancellationToken.None);

        await Assert.That(stream.ToArray()).IsEquivalentTo(PdfRasterFiles.Encode(Image, PdfRasterFileFormat.Tga, CancellationToken.None), CollectionOrdering.Matching);
    }

    /// <summary>Every format has a file name extension.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EveryFormatHasAnExtension()
    {
        foreach (var format in Enum.GetValues<PdfRasterFileFormat>())
        {
            await Assert.That(PdfRasterFiles.GetExtension(format)).IsNotEmpty();
        }
    }

    /// <summary>Makes the pixels: a half transparent first pixel (straight red 200, green 100, blue 50) and opaque ones after it.</summary>
    /// <returns>The BGRA bytes.</returns>
    private static byte[] CreatePixels()
    {
        var pixels = new byte[Width * Height * Bgra];
        for (var i = 0; i < pixels.Length; i += Bgra)
        {
            pixels[i] = Blue;
            pixels[i + GreenAt] = Green;
            pixels[i + BlueAt] = Red;
            pixels[i + AlphaAt] = byte.MaxValue;
        }

        pixels[AlphaAt] = Alpha;
        return pixels;
    }

    /// <summary>Makes the straight red-green-blue-alpha pixels the test image holds.</summary>
    /// <returns>The pixels.</returns>
    private static byte[] StraightRgba()
    {
        var pixels = CreatePixels();
        for (var i = 0; i < pixels.Length; i += Bgra)
        {
            (pixels[i], pixels[i + BlueAt]) = (pixels[i + BlueAt], pixels[i]);
        }

        return pixels;
    }
}
