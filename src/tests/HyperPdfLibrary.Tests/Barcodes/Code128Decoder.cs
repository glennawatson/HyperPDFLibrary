// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.Barcodes;

namespace HyperPdfLibrary.Tests.Barcodes;

/// <summary>Reads Code 128 ASCII symbols directly from their bars using ISO/IEC 15417 Table 1 and Annex A.</summary>
internal static class Code128Decoder
{
    /// <summary>The width of an ordinary symbol character.</summary>
    internal const int CharacterWidth = 11;

    /// <summary>The width of the final stop symbol.</summary>
    internal const int StopWidth = 13;

    /// <summary>The stop symbol's run lengths, starting on a bar.</summary>
    private const int Stop = 2_331_112;

    /// <summary>The first start code; start A is also the checksum modulus.</summary>
    private const int StartA = 103;

    /// <summary>The first printable character shared between the alphabetic sets.</summary>
    private const int Space = 32;

    /// <summary>The first set A value that represents a control character.</summary>
    private const int Control = 64;

    /// <summary>The first non-data value of an alphabetic code set.</summary>
    private const int DataEnd = 96;

    /// <summary>The single-character shift between A and B.</summary>
    private const int Shift = 98;

    /// <summary>The latch to C in either alphabetic set.</summary>
    private const int CodeC = 99;

    /// <summary>The latch to B in sets A and C.</summary>
    private const int CodeB = 100;

    /// <summary>The latch to A in sets B and C.</summary>
    private const int CodeA = 101;

    /// <summary>The radix for decimal pairs and for representing the six element widths as one lookup key.</summary>
    private const int Radix = 10;

    /// <summary>Table 1 element widths indexed by symbol character value, not including stop.</summary>
    private static readonly int[] Patterns =
    [
        212_222, 222_122, 222_221, 121_223, 121_322, 131_222, 122_213, 122_312, 132_212, 221_213,
        221_312, 231_212, 112_232, 122_132, 122_231, 113_222, 123_122, 123_221, 223_211, 221_132,
        221_231, 213_212, 223_112, 312_131, 311_222, 321_122, 321_221, 312_212, 322_112, 322_211,
        212_123, 212_321, 232_121, 111_323, 131_123, 131_321, 112_313, 132_113, 132_311, 211_313,
        231_113, 231_311, 112_133, 112_331, 132_131, 113_123, 113_321, 133_121, 313_121, 211_331,
        231_131, 213_113, 213_311, 213_131, 311_123, 311_321, 331_121, 312_113, 312_311, 332_111,
        314_111, 221_411, 431_111, 111_224, 111_422, 121_124, 121_421, 141_122, 141_221, 112_214,
        112_412, 122_114, 122_411, 142_112, 142_211, 241_211, 221_114, 413_111, 241_112, 134_111,
        111_242, 121_142, 121_241, 114_212, 124_112, 124_211, 411_212, 421_112, 421_211, 212_141,
        214_121, 412_121, 111_143, 111_341, 131_141, 114_113, 114_311, 411_113, 411_311, 113_141,
        114_131, 311_141, 411_131, 211_412, 211_214, 211_232,
    ];

    /// <summary>Reads the data, validating the start, weighted checksum and stop independently of the encoder's text field.</summary>
    /// <param name="symbol">The generated rows of modules.</param>
    /// <returns>The ASCII data or null for an invalid or non-ASCII symbol.</returns>
    internal static string? Decode(PdfBarcode symbol)
    {
        var stopAt = symbol.Columns - StopWidth;
        if (stopAt <= CharacterWidth || stopAt % CharacterWidth != 0 || Pattern(symbol, stopAt, StopWidth) != Stop)
        {
            return null;
        }

        var start = Value(symbol, 0);
        if (start < StartA)
        {
            return null;
        }

        var set = (char)('A' + start - StartA);
        var shift = false;
        var text = new StringBuilder();
        long sum = start;
        var checkAt = stopAt - CharacterWidth;
        for (var at = CharacterWidth; at < checkAt; at += CharacterWidth)
        {
            var value = Value(symbol, at);
            if (value < 0 || !Append(text, value, ref set, ref shift))
            {
                return null;
            }

            sum += (long)(at / CharacterWidth) * value;
        }

        return !shift && sum % StartA == Value(symbol, checkAt) ? text.ToString() : null;
    }

    /// <summary>Interprets a data character or changes the selected set.</summary>
    /// <param name="text">Decoded ASCII characters.</param>
    /// <param name="value">The value from Table 1.</param>
    /// <param name="set">The currently latched set.</param>
    /// <param name="shift">Whether the next data character uses the other alphabetic set.</param>
    /// <returns>Whether the symbol represents ASCII data or a legal set change.</returns>
    private static bool Append(StringBuilder text, int value, ref char set, ref bool shift)
    {
        if (set == 'C' && value < CodeB)
        {
            _ = text.Append((char)('0' + (value / Radix))).Append((char)('0' + (value % Radix)));
            return true;
        }

        if (value < DataEnd)
        {
            _ = text.Append(Alphabetic(value, (set == 'A') != shift));
            shift = false;
            return true;
        }

        if (shift)
        {
            return false;
        }

        if (value == Shift)
        {
            shift = true;
            return true;
        }

        var next = value switch { CodeA => 'A', CodeB => 'B', CodeC => 'C', _ => '\0' };
        if (next == '\0' || next == set)
        {
            return false;
        }

        set = next;
        return true;
    }

    /// <summary>Decodes a data word in one of the two alphabetic sets.</summary>
    /// <param name="value">The data word.</param>
    /// <param name="setA">Whether to use code set A.</param>
    /// <returns>The corresponding ASCII character.</returns>
    private static char Alphabetic(int value, bool setA) =>
        (char)(setA && value >= Control ? value - Control : value + Space);

    /// <summary>Looks up an eleven-module symbol character.</summary>
    /// <param name="symbol">The barcode.</param>
    /// <param name="at">The first module.</param>
    /// <returns>The symbol value, or -1 for an invalid pattern.</returns>
    private static int Value(PdfBarcode symbol, int at) => Array.IndexOf(Patterns, Pattern(symbol, at, CharacterWidth));

    /// <summary>Measures the widths of the alternating runs.</summary>
    /// <param name="symbol">The barcode.</param>
    /// <param name="at">The first module.</param>
    /// <param name="width">The number of modules to read.</param>
    /// <returns>The decimal run-width key, or -1 for a leading space.</returns>
    private static int Pattern(PdfBarcode symbol, int at, int width)
    {
        var dark = true;
        var length = 0;
        var pattern = 0;
        if (!symbol.IsDark(at, 0))
        {
            return -1;
        }

        for (var index = at; index < at + width; index++)
        {
            if (symbol.IsDark(index, 0) != dark)
            {
                pattern = (pattern * Radix) + length;
                length = 0;
                dark = !dark;
            }

            length++;
        }

        return (pattern * Radix) + length;
    }
}
