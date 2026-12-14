// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Barcodes;
using HyperPdfLibrary.Tests.Barcodes;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the emitted bars and the cost of switching between Code 128 character sets.</summary>
public sealed class Code128EncoderFuzzTests
{
    /// <summary>The ASCII character range ends immediately before this value.</summary>
    private const int AsciiCount = 128;

    /// <summary>The longest sequence of mixed characters and digit runs per sample.</summary>
    private const int MaxParts = 64;

    /// <summary>The former encoder latched set C for a run of at least this many digits.</summary>
    private const int DigitThreshold = 4;

    /// <summary>Set C represents a pair of digits per data word.</summary>
    private const int Pair = 2;

    /// <summary>Includes every ASCII character and weights digit runs around the latch and parity boundaries.</summary>
    [Test]
    public void EmittedBarsDecodeWithoutGrowing() =>
        Gen.OneOf(
                Gen.Char['\0', (char)(AsciiCount - 1)].Select(static c => c.ToString()),
                Gen.Char['0', '9'].Array[1, DigitThreshold + DigitThreshold].Select(static digits => new string(digits)))
            .Array[1, MaxParts].Sample(static parts => RoundTrips(string.Concat(parts)));

    /// <summary>Every individual ASCII character works before and after a generated run, including digits 96 through 99 in C.</summary>
    [Test]
    public void AllAsciiAcrossDigitRuns() =>
        Gen.Char['0', '9'].Array[1, DigitThreshold + 1].Sample(
            static digits =>
            {
                var run = new string(digits);
                for (var value = 0; value < AsciiCount; value++)
                {
                    if (!RoundTrips($"{(char)value}{run}96979899{(char)value}"))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: MaxParts);

    /// <summary>Compares the rendered symbol, not its stored source text.</summary>
    /// <param name="text">A nonempty ASCII string.</param>
    /// <returns>Whether the input was recovered and the module count was no larger than before.</returns>
    private static bool RoundTrips(string text)
    {
        var symbol = PdfBarcode.CreateCode128(text);
        return Code128Decoder.Decode(symbol) == text && symbol.Columns <= PreviousWidth(text);
    }

    /// <summary>Counts the old encoder's start, data and latch words without sharing any set logic with the current encoder.</summary>
    /// <param name="text">The input to encode.</param>
    /// <returns>The previous module count including the check and stop.</returns>
    private static int PreviousWidth(string text)
    {
        var set = ' ';
        var words = 0;
        var at = 0;
        while (at < text.Length)
        {
            var digits = text.AsSpan(at).IndexOfAnyExceptInRange('0', '9');
            digits = digits < 0 ? text.Length - at : digits;
            if (digits >= DigitThreshold || (set == 'C' && digits >= Pair))
            {
                words += PreviousDigitWords(digits, set, ref at);
                set = 'C';
            }
            else
            {
                var character = text[at];
                var wanted = PreviousAlphabet(character, set);
                words += set == wanted ? 1 : Pair;
                set = wanted;
                at++;
            }
        }

        return ((words + 1) * Code128Decoder.CharacterWidth) + Code128Decoder.StopWidth;
    }

    /// <summary>Counts a previous digit-run encoding and advances over the characters it consumed.</summary>
    /// <param name="digits">The length of the decimal run.</param>
    /// <param name="set">The code set in use before the run.</param>
    /// <param name="at">The input position.</param>
    /// <returns>The number of start, latch and data words emitted.</returns>
    private static int PreviousDigitWords(int digits, char set, ref int at)
    {
        var words = set == 'C' ? 0 : 1;
        if (set != 'C' && digits % Pair != 0)
        {
            words += set == ' ' ? Pair : 1;
            at++;
            digits--;
        }

        at += (digits / Pair) * Pair;
        return words + (digits / Pair);
    }

    /// <summary>Selects the old encoder's alphabet for a single character.</summary>
    /// <param name="character">The ASCII character.</param>
    /// <param name="set">The current set.</param>
    /// <returns>The next alphabetic set.</returns>
    private static char PreviousAlphabet(char character, char set) =>
        character < ' ' || (set == 'A' && character < '`') ? 'A' : 'B';
}
