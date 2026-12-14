// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks resolved embedding levels for strong characters, numbers and the punctuation adjacent to them.</summary>
public sealed class BidiFuzzTests
{
    /// <summary>European number separators and currency signs join adjacent numbers; paragraph direction determines the final whitespace.</summary>
    [Test]
    public void NumbersAndSurroundingMarks() => Gen.Byte.Sample(static seed =>
    {
        var digit = '0' + (seed % 0x0A);
        var arabic = 0x0660 + (seed % 0x0A);
        foreach (var baseLevel in new[] { Bidi.LeftToRight, Bidi.RightToLeft })
        {
            var latin = baseLevel == Bidi.LeftToRight ? (byte)0 : (byte)sizeof(ushort);
            if (!Matches(['A', digit, '+', digit, '$', '$', 0x0300, ' ', 0], baseLevel, [latin, latin, latin, latin, latin, latin, latin, baseLevel, baseLevel])
                || !Matches([' ', 0, ' '], baseLevel, [baseLevel, baseLevel, baseLevel])
                || !Matches(['א', '$', '$', digit, ',', digit, '$', ' '], baseLevel, [1, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, baseLevel])
                || !Matches(['ب', arabic, ',', digit, 0x0300, ' '], baseLevel, [1, 0x02, 0x02, 0x02, 0x02, baseLevel])
                || !Matches(['א', '+', ',', 'א', '$'], baseLevel, [1, 1, 1, 1, baseLevel]))
            {
                return false;
            }
        }

        return Bidi.FirstStrongLevel([digit, ' ', 'א']) == Bidi.RightToLeft && Bidi.FirstStrongLevel([digit, 'ب']) == Bidi.RightToLeft
            && Bidi.FirstStrongLevel([digit, 'A']) == Bidi.LeftToRight && Bidi.FirstStrongLevel([digit, ' ']) == Bidi.LeftToRight;
    });

    /// <summary>Resolves a paragraph and compares every level with the expected visual direction.</summary>
    /// <param name="text">The Unicode scalar values.</param>
    /// <param name="start">The paragraph level.</param>
    /// <param name="expected">The expected levels.</param>
    /// <returns>Whether all levels agree.</returns>
    private static bool Matches(int[] text, byte start, ReadOnlySpan<byte> expected)
    {
        var output = new byte[text.Length];
        Bidi.ResolveLevels(text, start, output);
        return expected.SequenceEqual(output);
    }
}
