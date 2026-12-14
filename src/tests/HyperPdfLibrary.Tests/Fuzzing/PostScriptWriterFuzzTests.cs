// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Compat;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the geometry and data represented by PostScript operands.</summary>
public sealed class PostScriptWriterFuzzTests
{
    /// <summary>Horizontal distance between a quadratic endpoint and its control.</summary>
    private const int Step = 3;

    /// <summary>The number of compressed arrays to round-trip.</summary>
    private const int Samples = 64;

    /// <summary>The current point after closing a path is the point of its most recent move.</summary>
    [Test]
    public void QuadraticAfterCloseUsesSubpathStart() =>
        Gen.Byte.Sample(static x =>
        {
            var path = new PdfPathBuilder();
            path.MoveTo(0, 1);
            path.MoveTo(x, 0);
            path.LineTo(x + Step, 1);
            path.Close();
            var end = x + Step + Step;
            path.QuadTo(x + Step, 0, end, 0);
            path.CubicTo(x, 1, x, 0, x, 1);
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            new PostScriptWriter(output).Path(path.Detach());
            var expected = string.Create(CultureInfo.InvariantCulture, $"closepath {x + Step - 1} 0 {end - Step + 1} 0 {end} 0 curveto {x} 1 {x} 0 {x} 1 curveto ");
            return output.ToString().EndsWith(expected, StringComparison.Ordinal);
        });

    /// <summary>Finite values print without an exponent and non-finite values produce zero.</summary>
    [Test]
    public void NumbersUsePostScriptDecimalSyntax() =>
        Gen.OneOf(Gen.Float, Gen.OneOf(float.NaN, float.NegativeInfinity, float.PositiveInfinity, float.MinValue, float.MaxValue)).Sample(static value =>
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            new PostScriptWriter(output).Number(value);
            var expected = float.IsFinite(value) ? value.ToString("0.####", CultureInfo.InvariantCulture) : "0";
            return output.ToString() == $"{expected} " && PostScriptWriter.Format(value) == expected;
        });

    /// <summary>Both data representations reproduce the original bytes.</summary>
    [Test]
    public void HexAndCompressedDataRoundTrip() =>
        FuzzInputs.Bytes.Sample(
            static bytes =>
            {
                using var output = new StringWriter(CultureInfo.InvariantCulture);
                var writer = new PostScriptWriter(output);
                writer.HexData(bytes);
                var hex = output.ToString().Replace("\n", string.Empty, StringComparison.Ordinal);
                _ = output.GetStringBuilder().Clear();
                writer.CompressedData(bytes);
                var compressed = default(PooledBuffer);
                var plain = default(PooledBuffer);
                try
                {
                    return hex == $"<{Convert.ToHexString(bytes)}>"
                        && SpanFilterCoding.DecodeAscii85(Encoding.ASCII.GetBytes(output.ToString()), ref compressed, CancellationToken.None)
                        && ZLibCodec.Decompress(compressed.WrittenSpan, false, ref plain, CancellationToken.None)
                        && plain.WrittenSpan.SequenceEqual(bytes);
                }
                finally
                {
                    plain.Dispose();
                    compressed.Dispose();
                }
            },
            iter: Samples);
}
