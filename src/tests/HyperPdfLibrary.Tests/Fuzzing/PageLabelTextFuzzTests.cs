// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Decodes a generated page label independently to verify its numbering and prefix.</summary>
public sealed class PageLabelTextFuzzTests
{
    /// <summary>The maximum length of repeated letters in a page label.</summary>
    private const int LetterLimit = 100;

    /// <summary>The largest number shown in Roman numerals rather than decimal digits.</summary>
    private const int RomanLimit = 100_000;

    /// <summary>The number of letters in one cycle.</summary>
    private const int Alphabet = 26;

    /// <summary>A prefix is unchanged and each numeral denotes the original page number.</summary>
    [Test]
    public void NumbersRoundTripThroughTheirDisplayStyles() =>
        Gen.Select(Gen.OneOf(Gen.Int, Gen.Int[-1, RomanLimit], Gen.Int[1, Alphabet * LetterLimit]), Gen.Bool).Sample(static (number, prefixed) =>
        {
            var prefix = prefixed ? "章·" : string.Empty;
            var bytes = PdfText.Encode(prefix);
            foreach (var style in "DRrAaZ")
            {
                var text = PageLabelText.Create(bytes, number, (byte)style);
                var expectedEmpty = style == 'Z' || (number <= 0 && style != 'D');
                if (expectedEmpty)
                {
                    if (text != (prefixed ? prefix : null))
                    {
                        return false;
                    }

                    continue;
                }

                if (text is null || !text.StartsWith(prefix, StringComparison.Ordinal) || !Matches(text[prefix.Length..], number, style))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Interprets a numeric label without using the formatter.</summary>
    /// <param name="suffix">The displayed number.</param>
    /// <param name="number">The expected number.</param>
    /// <param name="style">The requested style.</param>
    /// <returns>Whether the label denotes the expected number.</returns>
    private static bool Matches(string suffix, int number, char style)
    {
        if (style == 'D' || (style is 'R' or 'r' && number > RomanLimit) || (style is 'A' or 'a' && number > Alphabet * LetterLimit))
        {
            return suffix == number.ToString(CultureInfo.InvariantCulture);
        }

        return style is 'A' or 'a'
            ? suffix == new string((char)(style + ((number - 1) % Alphabet)), 1 + ((number - 1) / Alphabet))
            : RomanIs(suffix, number, style);
    }

    /// <summary>Reads Roman digits right to left, subtracting smaller digits before larger ones.</summary>
    /// <param name="suffix">The digits.</param>
    /// <param name="number">The expected value.</param>
    /// <param name="style">The requested case.</param>
    /// <returns>Whether the value and case agree.</returns>
    private static bool RomanIs(string suffix, int number, char style)
    {
        var total = 0;
        var last = 0;
        foreach (var character in suffix.Reverse())
        {
            if (char.IsUpper(character) != (style == 'R'))
            {
                return false;
            }

            var value = char.ToUpperInvariant(character) switch
            {
                'I' => 1, 'V' => 0x5, 'X' => 0xA, 'L' => 0x32, 'C' => 0x64, 'D' => 0x1F4, 'M' => 0x3E8, _ => 0,
            };
            total += value < last ? -value : value;
            last = value;
        }

        return total == number;
    }
}
