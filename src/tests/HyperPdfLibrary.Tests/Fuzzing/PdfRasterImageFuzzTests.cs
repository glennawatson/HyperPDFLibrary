// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks byte, channel and row bounds before any pixel allocation or image coding.</summary>
public sealed class PdfRasterImageFuzzTests
{
    /// <summary>The bits per byte in a packed black-and-white row.</summary>
    private const int Bits = 8;

    /// <summary>The number of channels in an RGB pixel.</summary>
    private const int Rgb = 3;

    /// <summary>The number of channels in a BGRA pixel.</summary>
    private const int Bgra = 4;

    /// <summary>Row storage rounds packed bits up to a whole byte, including the largest valid integer width.</summary>
    [Test]
    public void RowLengthAndValidationUseTheSameWideArithmetic() =>
        Gen.Select(
            Gen.OneOf(Gen.Int[0, byte.MaxValue], Gen.Int[int.MaxValue - Bits, int.MaxValue]),
            Gen.OneOf(PdfRasterFormat.Bilevel1, PdfRasterFormat.Gray8, PdfRasterFormat.Rgb24, PdfRasterFormat.Bgra32),
            Gen.Byte,
            FuzzInputs.Bytes).Sample(
            static (width, format, height, pixels) =>
            {
                var image = new PdfRasterImage(format, width, height, pixels);
                var expected = format switch
                {
                    PdfRasterFormat.Bilevel1 => ((long)width + Bits - 1) / Bits,
                    PdfRasterFormat.Gray8 => width,
                    PdfRasterFormat.Rgb24 => (long)width * Rgb,
                    PdfRasterFormat.Bgra32 => (long)width * Bgra,
                    _ => throw new InvalidOperationException(),
                };
                try
                {
                    if (image.RowBytes != expected)
                    {
                        return false;
                    }

                    image.Validate();
                    return width > 0 && height != 0 && pixels.Length >= expected * height;
                }
                catch (OverflowException)
                {
                    return expected > int.MaxValue;
                }
                catch (ArgumentException)
                {
                    return width == 0 || height == 0 || pixels.Length < expected * height;
                }
            });

    /// <summary>An unknown format has no implied storage layout.</summary>
    /// <returns>The property run.</returns>
    [Test]
    public Task UnknownFormatsHaveNoStride() =>
        Gen.Byte.SampleAsync(static async value =>
        {
            var image = new PdfRasterImage((PdfRasterFormat)(-1 - value), 1, 1, new byte[] { value });
            await Assert.That(() => image.RowBytes).Throws<ArgumentOutOfRangeException>();
            var unspecified = image with { Format = PdfRasterFormat.None };
            await Assert.That(unspecified.Validate).Throws<ArgumentOutOfRangeException>();
        });
}
