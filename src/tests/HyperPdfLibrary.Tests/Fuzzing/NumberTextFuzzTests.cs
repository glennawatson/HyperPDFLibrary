// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page label formatting by recovering the page number from its displayed label.</summary>
public sealed class NumberTextFuzzTests
{
    /// <summary>The values of single Roman numeral letters.</summary>
    private static readonly Dictionary<char, int> Numerals = new() { ['I'] = 1, ['V'] = 5, ['X'] = 10, ['L'] = 50, ['C'] = 100, ['D'] = 500, ['M'] = 1000 };

    /// <summary>Nonpositive page numbers stay decimal. Positive labels keep their case and decode to the original number.</summary>
    [Test]
    public void LabelsIdentifyThePage() =>
        Gen.Select(Gen.Short, Gen.Enum<PdfNumberFormat>()).Sample(static (number, format) =>
        {
            var text = NumberText.Format(number, format);
            if (number <= 0 || format == PdfNumberFormat.Decimal)
            {
                return text == number.ToString(CultureInfo.InvariantCulture);
            }

            var upper = text.ToUpperInvariant();
            var lower = format is PdfNumberFormat.LowerRoman or PdfNumberFormat.LowerAlpha;
            if (text != (lower ? upper.ToLowerInvariant() : upper))
            {
                return false;
            }

            if (format is PdfNumberFormat.UpperAlpha or PdfNumberFormat.LowerAlpha)
            {
                const int Alphabet = 26;
                return upper.All(ch => ch == upper[0]) && ((upper.Length - 1) * Alphabet) + upper[0] - 'A' + 1 == number;
            }

            var total = 0;
            var previous = 0;
            foreach (var ch in upper)
            {
                var value = Numerals[ch];
                if (value > previous)
                {
                    total -= previous + previous;
                }

                total += value;
                previous = value;
            }

            return total == number;
        });
}
