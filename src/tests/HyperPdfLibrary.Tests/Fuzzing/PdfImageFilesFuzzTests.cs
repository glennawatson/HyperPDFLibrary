// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.ImageFiles;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks format detection, straight-alpha channels, stream offsets and dimension limits.</summary>
public sealed class PdfImageFilesFuzzTests
{
    /// <summary>The longest supported side.</summary>
    private const int MaximumSide = ushort.MaxValue;

    /// <summary>The maximum number of pixels, including packed pixels.</summary>
    private const long MaximumPixels = 1L << 27;

    /// <summary>The length of one four-channel pixel.</summary>
    private const int Channels = 4;

    /// <summary>The location of blue in an RGBA pixel.</summary>
    private const int Blue = 2;

    /// <summary>The location of alpha in an RGBA pixel.</summary>
    private const int Alpha = Channels - 1;

    /// <summary>The assembly resource prefix for the sample images.</summary>
    private const string ResourcePrefix = "HyperPdfLibrary.Tests.ImageFiles.";

    /// <summary>Each packed format decodes from the current offset, regardless of the bytes before it.</summary>
    /// <param name="fileName">The embedded picture.</param>
    /// <param name="format">Its expected packed pixel format.</param>
    /// <returns>The property run.</returns>
    [Test]
    [Arguments("bilevel.png", PdfRasterFormat.Bilevel1)]
    [Arguments("rgb.png", PdfRasterFormat.Rgb24)]
    [Arguments("alpha.png", PdfRasterFormat.Bgra32)]
    [Arguments("img.gif", PdfRasterFormat.Rgb24)]
    [Arguments("trans.gif", PdfRasterFormat.Bgra32)]
    [Arguments("bilevel.bmp", PdfRasterFormat.Bilevel1)]
    [Arguments("rgb24.bmp", PdfRasterFormat.Rgb24)]
    [Arguments("g4.tif", PdfRasterFormat.Bilevel1)]
    [Arguments("gray.tif", PdfRasterFormat.Gray8)]
    [Arguments("tiff_None.tif", PdfRasterFormat.Rgb24)]
    public async Task PackedRowsStartAtStreamPosition(string fileName, PdfRasterFormat format)
    {
        using var budget = FuzzInputs.Budget();
        await using var resource = typeof(PdfImageFilesFuzzTests).Assembly.GetManifestResourceStream(ResourcePrefix + fileName)!;
        await using var file = new MemoryStream();
        await resource.CopyToAsync(file, budget.Token);
        var bytes = file.ToArray();
        var expected = PdfImageFiles.Decode(bytes, budget.Token);
        await FuzzInputs.Bytes.SampleAsync(async prefix =>
        {
            using var sampleBudget = FuzzInputs.Budget();
            await using var input = new MemoryStream([.. prefix, .. bytes]);
            input.Position = prefix.Length;
            var decoded = await PdfImageFiles.DecodeAsync(input, sampleBudget.Token);
            return decoded.Format == format && decoded.Width == expected.Width && decoded.Height == expected.Height && decoded.Pixels.Span.SequenceEqual(expected.Pixels.Span);
        });
    }

    /// <summary>The two TIFF byte orders, both GIF versions and JPEG can have any trailing bytes.</summary>
    [Test]
    public void SignaturesIgnoreTheRestOfTheFile() => FuzzInputs.Bytes.Sample(static suffix =>
        PdfImageFiles.Detect([0x49, 0x49, 0x2A, 0x00, .. suffix]) == PdfImageFileFormat.Tiff
        && PdfImageFiles.Detect([0x4D, 0x4D, 0x00, 0x2A, .. suffix]) == PdfImageFileFormat.Tiff
        && PdfImageFiles.Detect([.. "GIF87a"u8, .. suffix]) == PdfImageFileFormat.Gif
        && PdfImageFiles.Detect([.. "GIF89a"u8, .. suffix]) == PdfImageFileFormat.Gif
        && PdfImageFiles.Detect([0xFF, 0xD8, 0xFF, .. suffix]) == PdfImageFileFormat.Jpeg);

    /// <summary>
    /// Decoding starts at the stream's current position and preserves straight alpha even in fully transparent pixels. A BMP of an opaque
    /// picture has no alpha channel, so it decodes to the same colours as RGB.
    /// </summary>
    /// <param name="format">The encoding used to store the pixel.</param>
    /// <returns>The property run.</returns>
    [Test]
    [Arguments(ImageFileFormat.Bmp)]
    [Arguments(ImageFileFormat.Tiff)]
    public Task DecodeAsyncPreservesStraightAlpha(ImageFileFormat format) =>
        Gen.Select(Gen.Byte.Array[Alpha], Gen.OneOf(Gen.Const(byte.MinValue), Gen.Const(byte.MaxValue), Gen.Byte), FuzzInputs.Bytes).SampleAsync(async (rgb, alpha, prefix) =>
        {
            var rgba = new[] { rgb[0], rgb[1], rgb[Blue], alpha };
            using var budget = FuzzInputs.Budget();
            var encoded = new ArrayBufferWriter<byte>();
            ImageEncoders.Encode(format, rgba, new(1, 1), encoded, budget.Token);
            await using var stream = new MemoryStream();
            stream.Write(prefix);
            stream.Write(encoded.WrittenSpan);
            stream.Position = prefix.Length;
            var image = await PdfImageFiles.DecodeAsync(stream, budget.Token);
            var isRgb = format == ImageFileFormat.Bmp && alpha == byte.MaxValue;
            var expected = isRgb ? rgb : new[] { rgb[Blue], rgb[1], rgb[0], alpha };
            return image.Width == 1 && image.Height == 1 && image.Format == (isRgb ? PdfRasterFormat.Rgb24 : PdfRasterFormat.Bgra32) && image.Pixels.Span.SequenceEqual(expected);
        });

    /// <summary>Grey samples do not gain colour channels when stored in a PNG.</summary>
    [Test]
    public void GrayscalePngKeepsEachSample() => Gen.Byte.Array[1, FuzzInputs.MaximumTokens].Sample(static gray =>
    {
        using var budget = FuzzInputs.Budget();
        var encoded = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeGrayscale(gray, new(gray.Length, 1), gray.Length, PngGrayscaleDepth.Eight, false, encoded, budget.Token);
        var image = PdfImageFiles.Decode(encoded.WrittenSpan, budget.Token);
        return image.Width == gray.Length && image.Height == 1 && image.Format == PdfRasterFormat.Gray8 && image.Pixels.Span.SequenceEqual(gray);
    });

    /// <summary>Every sample checks each side independently as well as the joint pixel limit without allocating pixels.</summary>
    [Test]
    public void DimensionsMeetBothSideAndPixelLimits() => Gen.Int[1, MaximumSide].Sample(static side =>
        SizeIsAccepted(side, 1) && SizeIsAccepted(1, side)
        && !SizeIsAccepted(0, side) && !SizeIsAccepted(side, 0)
        && !SizeIsAccepted(MaximumSide + 1, side) && !SizeIsAccepted(side, MaximumSide + 1)
        && !SizeIsAccepted(MaximumSide, MaximumSide)
        && SizeIsAccepted(side, side) == ((long)side * side <= MaximumPixels));

    /// <summary>Checks whether the pre-allocation size check accepts a pair of sides.</summary>
    /// <param name="width">The column count.</param>
    /// <param name="height">The row count.</param>
    /// <returns>Whether the check accepted the size.</returns>
    private static bool SizeIsAccepted(int width, int height)
    {
        try
        {
            PdfImageFiles.CheckSize(new(width, height));
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
