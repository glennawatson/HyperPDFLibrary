// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Syntax;

namespace HyperPdfLibrary.Conformance;

/// <summary>Detects ToUnicode ranges whose endpoints differ outside the final byte or run backwards (Adobe Technical Note 5014, 7.2).</summary>
internal static class PdfAConversionBfRanges
{
    /// <summary>The two hex digits of the final source byte.</summary>
    private const int ByteDigits = 2;

    /// <summary>Checks source ranges, ignoring comments, string contents and destination arrays.</summary>
    /// <param name="cmap">The ToUnicode CMap.</param>
    /// <returns>Whether an actual range cannot be represented within a single block of 256 codes.</returns>
    internal static bool HasCrossingRange(ReadOnlySpan<byte> cmap)
    {
        var lexer = new PdfLexer(cmap);
        var inRanges = false;
        while (lexer.Next() is var kind && kind != PdfTokenKind.EndOfData)
        {
            if (kind == PdfTokenKind.Keyword)
            {
                inRanges = lexer.Lexeme.SequenceEqual("beginbfrange"u8);
            }
            else if (inRanges && kind == PdfTokenKind.HexString)
            {
                var first = lexer.Lexeme;
                if (lexer.Peek() != PdfTokenKind.HexString)
                {
                    continue;
                }

                _ = lexer.Next();
                if (Crosses(first, lexer.Lexeme))
                {
                    return true;
                }

                SkipDestination(ref lexer);
            }
        }

        return false;
    }

    /// <summary>Compares hex digits without assuming the code fits in a machine integer.</summary>
    /// <param name="first">The lower source code.</param>
    /// <param name="last">The upper source code.</param>
    /// <returns>Whether the codes have different lengths, prefixes, or descending values.</returns>
    private static bool Crosses(ReadOnlySpan<byte> first, ReadOnlySpan<byte> last)
    {
        var digits = 0;
        var difference = -1;
        while (TryDigit(ref first, out var low))
        {
            if (!TryDigit(ref last, out var high) || (difference < 0 && high < low))
            {
                return true;
            }

            if (difference < 0 && high != low)
            {
                difference = digits;
            }

            digits++;
        }

        return TryDigit(ref last, out _) || (difference >= 0 && digits - difference > ByteDigits);
    }

    /// <summary>Advances past whitespace and other non-digits as the lenient reader does.</summary>
    /// <param name="bytes">The bytes still to scan.</param>
    /// <param name="value">The next hexadecimal digit, or zero at the end.</param>
    /// <returns>Whether a digit was found.</returns>
    private static bool TryDigit(ref ReadOnlySpan<byte> bytes, out int value)
    {
        while (!bytes.IsEmpty)
        {
            var current = bytes[0];
            bytes = bytes[1..];
            value = PdfASyntaxCharacters.HexValue(current);
            if (value >= 0)
            {
                return true;
            }
        }

        value = 0;
        return false;
    }

    /// <summary>Consumes only the destination, so the next range or block remains available.</summary>
    /// <param name="lexer">The reader after the second source code.</param>
    private static void SkipDestination(ref PdfLexer lexer)
    {
        if (lexer.Peek() == PdfTokenKind.HexString)
        {
            _ = lexer.Next();
        }
        else if (lexer.Peek() == PdfTokenKind.ArrayStart)
        {
            _ = lexer.Next();
            while (lexer.Next() is not (PdfTokenKind.ArrayEnd or PdfTokenKind.EndOfData))
            {
                // A destination sequence provides Unicode strings, not source codes.
            }
        }
    }
}
