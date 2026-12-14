// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks integer round trips, deep fractional scales and the formatter's documented fallback forms.</summary>
public sealed class PdfNumberFuzzTests
{
    /// <summary>Enough leading fractional zeroes to include subnormal doubles.</summary>
    private const int MaximumZeroes = 330;

    /// <summary>A fraction with an exact binary and decimal representation.</summary>
    private const double OneEighth = 0.125;

    /// <summary>The largest integer that can fit in a one-byte decimal span.</summary>
    private const byte LastSingleDigit = 9;

    /// <summary>All signed integers, including the asymmetric lower boundary, round-trip exactly.</summary>
    [Test]
    public void EverySignedIntegerRoundTrips() =>
        Gen.Long.Sample(static integer =>
        {
            var buffer = new byte[PdfNumber.MaxFormattedLength];
            foreach (var value in new[] { integer, long.MinValue, long.MaxValue })
            {
                var length = PdfNumber.Format(value, buffer);
                if (!PdfNumber.TryParse(buffer.AsSpan(0, length), out var parsed) || parsed.Kind != PdfKind.Integer || parsed.AsInteger() != value)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Leading zeroes after a decimal point continue to move the significant digit right.</summary>
    [Test]
    public void DeepFractionsKeepTheirScale() =>
        Gen.Select(Gen.Int[1, MaximumZeroes], Gen.Bool).Sample(static (zeroes, negative) =>
        {
            var text = $"{(negative ? "-" : "+")}0.{new string('0', zeroes)}1";
            var bytes = Encoding.ASCII.GetBytes(text);
            var expected = double.Parse(text, CultureInfo.InvariantCulture);
            return PdfNumber.TryParse(bytes, out var parsed) && BitConverter.DoubleToInt64Bits(parsed.AsNumber()) == BitConverter.DoubleToInt64Bits(expected)
                && PdfNumber.TryParseSingle(bytes, out var single) && BitConverter.SingleToInt32Bits(single) == BitConverter.SingleToInt32Bits((float)expected);
        });

    /// <summary>Finite fractional values follow the six- or ten-decimal formats; unrepresentable reals have finite PDF forms.</summary>
    [Test]
    public void RealFormattingHasNoExponentOrNegativeZero() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (digit, precise) =>
        {
            var values = new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, double.MaxValue, double.MinValue, -double.Epsilon, -1.000000000001, digit + OneEighth };
            var buffer = new byte[PdfNumber.MaxFormattedLength];
            foreach (var value in values)
            {
                var written = precise ? PdfNumber.FormatPrecise(value, buffer) : PdfNumber.Format(value, buffer);
                var expected = Expected(value, precise);
                if (Encoding.ASCII.GetString(buffer, 0, written) != expected)
                {
                    return false;
                }
            }

            return PdfNumber.Format(digit + OneEighth, buffer.AsSpan(0, 1)) == (digit > LastSingleDigit ? 0 : 1);
        });

    /// <summary>Formats the value through the framework's bounded fixed-point representation.</summary>
    /// <param name="value">The real number.</param>
    /// <param name="precise">Whether ten fractional digits are kept.</param>
    /// <returns>The expected PDF form.</returns>
    private static string Expected(double value, bool precise)
    {
        if (!double.IsFinite(value))
        {
            return "0";
        }

        if (Math.Abs(value) >= long.MaxValue)
        {
            return (value < 0 ? -long.MaxValue : long.MaxValue).ToString(CultureInfo.InvariantCulture);
        }

        var text = value.ToString(precise ? "0.##########" : "0.######", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }
}
