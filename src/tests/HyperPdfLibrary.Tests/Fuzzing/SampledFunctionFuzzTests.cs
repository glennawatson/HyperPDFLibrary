// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Functions;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks bit-packed samples and validation before allocating a sample table.</summary>
public sealed class SampledFunctionFuzzTests
{
    /// <summary>Two samples at up to 32 bits each.</summary>
    private const int MaxBytes = 8;

    /// <summary>Bits per byte.</summary>
    private const int Bits = 8;

    /// <summary>Tolerance for interpolation.</summary>
    private const float Tolerance = 1e-5F;

    /// <summary>All accepted sample widths decode in big-endian bit order, including samples not aligned to bytes.</summary>
    [Test]
    public void BitPackedInterpolation() => Gen.Select(Gen.Byte.Array[MaxBytes], Gen.Byte).Sample(static (bytes, seed) =>
    {
        int[] widths = [0x01, 0x02, 0x04, 0x08, 0x0c, 0x10, 0x18, 0x20];
        var position = (float)seed / byte.MaxValue;
        foreach (var bits in widths)
        {
            var function = Parse($"/Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample {bits}", bytes)!;
            var low = Sample(bytes, 0, bits);
            var high = Sample(bytes, bits, bits);
            var output = new float[1];
            function.Evaluate([position], output);
            if (Math.Abs(output[0] - (low + (position * (high - low)))) > Tolerance)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Dimensions, sample count, coding intervals and stream length must agree.</summary>
    [Test]
    public void InvalidTablesAreRejected() => Gen.Byte.Sample(static seed =>
    {
        const string valid = "/Domain [0 1] /Range [0 1]";
        var domain = string.Join(' ', Enumerable.Repeat("0 1", MaxBytes + 1));
        string[] invalid =
        [
            "/Domain [0 1] /Size [1] /BitsPerSample 8", $"/Domain [{domain}] /Range [0 1]",
            valid, $"{valid} /Size [] /BitsPerSample 8", $"{valid} /Size [0] /BitsPerSample 8", $"{valid} /Size [2147483647] /BitsPerSample 8",
            $"{valid} /Size [1] /BitsPerSample 0", $"{valid} /Size [1] /BitsPerSample 3", $"{valid} /Size [1] /BitsPerSample 33",
            $"{valid} /Size [1] /BitsPerSample 8 /Encode [0]", $"{valid} /Size [1] /BitsPerSample 8 /Decode [0]", $"{valid} /Size [100] /BitsPerSample 8",
        ];
        var multi = Parse("/Domain [0 1 0 1] /Range [0 1] /Size [1 1] /BitsPerSample 8", [seed])!;
        var combined = FixTestHelpers.Array(Stream("/Domain [0 1 0 1] /Range [0 1] /Size [1 1] /BitsPerSample 8", [seed]));
        return multi.InputCount == FunctionReader.PairSize && Array.TrueForAll(invalid, text => Parse(text, [seed]) is null) && PdfFunction.Parse(combined) is null;
    });

    /// <summary>Reads one sample using one bit at a time as the reference.</summary>
    /// <param name="bytes">Packed samples.</param>
    /// <param name="start">First bit.</param>
    /// <param name="width">Bits per sample.</param>
    /// <returns>A sample in the unit interval.</returns>
    private static float Sample(byte[] bytes, int start, int width)
    {
        var sample = 0L;
        for (var i = start; i < start + width; i++)
        {
            sample = (sample << 1) | (uint)((bytes[i / Bits] >> (Bits - 1 - (i % Bits))) & 1);
        }

        return (float)((double)sample / ((1L << width) - 1));
    }

    /// <summary>Parses a sampled function.</summary>
    /// <param name="entries">Function settings.</param>
    /// <param name="bytes">The sample table.</param>
    /// <returns>The function, or null when invalid.</returns>
    private static PdfFunction? Parse(string entries, byte[] bytes) => PdfFunction.Parse(Stream(entries, bytes));

    /// <summary>Builds a sampled-function stream.</summary>
    /// <param name="entries">Function settings.</param>
    /// <param name="bytes">Packed samples.</param>
    /// <returns>The stream value.</returns>
    private static PdfValue Stream(string entries, byte[] bytes) =>
        PdfValue.FromStream(new(PdfFunctionFuzzTests.Value($"<< /FunctionType 0 {entries} >>").AsDictionary()!, bytes));
}
