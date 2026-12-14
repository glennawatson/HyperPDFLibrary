// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks channel order, bit order, compositing, and which bytes a slice exposes.</summary>
public sealed class RasterSamplesFuzzTests
{
    /// <summary>The number of bitonal pixels per byte.</summary>
    private const int Bits = 8;

    /// <summary>Flattening blends straight RGB with white using the source alpha; keeping alpha only reorders BGRA.</summary>
    [Test]
    public void BgraIsReorderedAndComposited() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (blue, green, red, alpha) =>
        {
            var samples = RasterSamples.From(new(PdfRasterFormat.Bgra32, 1, 1, new byte[] { blue, green, red, alpha }));
            byte[] expected = [red, green, blue, alpha];
            byte[] flat = [Blend(red, alpha), Blend(green, alpha), Blend(blue, alpha)];
            return samples.ToRedGreenBlueAlpha().AsSpan().SequenceEqual(expected) && samples.OverWhite().Data.AsSpan().SequenceEqual(flat);
        });

    /// <summary>The most significant bit is the leftmost pixel, and padding bits do not appear as extra pixels.</summary>
    [Test]
    public void BilevelRowsExpandMostSignificantBitFirst() =>
        Gen.Select(Gen.Byte, Gen.Int[1, Bits]).Sample(static (packed, width) =>
        {
            var samples = RasterSamples.From(new(PdfRasterFormat.Bilevel1, width, 1, new byte[] { packed }));
            var expected = Enumerable.Range(0, width).Select(i => ((packed >> (Bits - 1 - i)) & 1) != 0 ? byte.MaxValue : (byte)0);
            return samples.IsGrey && samples.RowBytes == width && expected.SequenceEqual(samples.Data);
        });

    /// <summary>Only the selected pixels are copied, including for memory that does not expose a backing array.</summary>
    [Test]
    public void GreyPixelsHonorTheirSlice() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (value, offset, managed) =>
        {
            var bytes = offset ? new byte[] { 0, value } : [value, 0];
            using var manager = new MemoryStreamsFuzzTests.ByteMemory(bytes);
            var memory = managed ? manager.Memory : bytes.AsMemory();
            var raster = new PdfRasterImage(PdfRasterFormat.Gray8, 1, 1, memory.Slice(offset ? 1 : 0, 1));
            return RasterSamples.From(raster).Data.AsSpan().SequenceEqual([value]);
        });

    /// <summary>Measures the expected straight-alpha composite in units of one sample.</summary>
    /// <param name="channel">The source channel.</param>
    /// <param name="alpha">The source coverage.</param>
    /// <returns>The rounded channel on white.</returns>
    private static byte Blend(byte channel, byte alpha) => (byte)Math.Round(byte.MaxValue + ((channel - byte.MaxValue) * (alpha / (double)byte.MaxValue)));
}
