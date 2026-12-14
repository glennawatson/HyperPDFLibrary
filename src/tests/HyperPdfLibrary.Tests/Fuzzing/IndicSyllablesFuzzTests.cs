// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Indic syllable boundaries and base consonants before OpenType substitutions.</summary>
public sealed class IndicSyllablesFuzzTests
{
    /// <summary>A conjunct can contain a nukta and a joiner; the first unrelated consonant starts a new syllable.</summary>
    [Test]
    public void ConjunctStopsAfterAttachedMarks() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, join) =>
    {
        var joiner = join ? IndicCategory.Joiner : IndicCategory.NonJoiner;
        var nucleus = seed % sizeof(ushort) == 0 ? IndicCategory.Consonant : IndicCategory.Vowel;
        IndicCategory[] items = [nucleus, IndicCategory.Nukta, IndicCategory.Halant, joiner, IndicCategory.Consonant,
            IndicCategory.MatraBefore, IndicCategory.Matra, IndicCategory.Nukta, IndicCategory.Modifier, joiner, IndicCategory.Consonant];
        for (var end = 1; end < items.Length; end++)
        {
            if (IndicSyllables.End(items.AsSpan(0, end), 0) != end)
            {
                return false;
            }
        }

        return IndicSyllables.End(items, 0) == items.Length - 1 && IndicSyllables.End([joiner, nucleus], 0) == 1;
    });

    /// <summary>A joined ra or Bengali ya takes a subjoined form; an intervening non-joiner also belongs to the virama sequence.</summary>
    [Test]
    public void SubjoinedLettersDoNotBecomeTheBase() => Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (bengali, join, glyph) =>
    {
        const int Ra = 0x0930;
        const int BengaliYa = 0x09AF;
        var baseLetter = new GlyphRecord(glyph, 0, 0x0915) { Flags = GlyphFlags.Consonant };
        var subjoined = baseLetter with { CodePoint = bengali ? BengaliYa : Ra };
        var halant = new GlyphRecord { Flags = GlyphFlags.Halant };
        var joiner = new GlyphRecord { Flags = join ? GlyphFlags.Joiner : GlyphFlags.NonJoiner };
        GlyphRecord[] conjunct = [baseLetter, halant, joiner, subjoined, halant, subjoined];
        if (IndicSyllables.FindBase(conjunct, 0, conjunct.Length) != 0
            || IndicSyllables.FindBase([baseLetter, subjoined], 0, sizeof(ushort)) != 1
            || IndicSyllables.FindBase([baseLetter, new(glyph, 0, ' '), subjoined], 0, 0x03) != sizeof(ushort))
        {
            return false;
        }

        GlyphRecord[] reph = [subjoined with { CodePoint = Ra }, halant, baseLetter];
        if (!IndicSyllables.IsRephCandidate(reph, 0, reph.Length))
        {
            return false;
        }

        reph[^1] = joiner;
        if (IndicSyllables.IsRephCandidate(reph, 0, reph.Length))
        {
            return false;
        }

        reph[1] = baseLetter;
        if (IndicSyllables.IsRephCandidate(reph, 0, reph.Length))
        {
            return false;
        }

        reph[0].Flags = GlyphFlags.None;
        return !IndicSyllables.IsRephCandidate(reph, 0, reph.Length)
            && IndicSyllables.FindBase([halant, joiner], 0, sizeof(ushort)) == -1;
    });
}
