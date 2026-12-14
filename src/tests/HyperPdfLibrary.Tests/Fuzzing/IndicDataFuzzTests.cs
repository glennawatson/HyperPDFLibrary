// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Indic shaping categories, reordering signs and canonical split-vowel decompositions.</summary>
public sealed class IndicDataFuzzTests
{
    /// <summary>Each script classifies its ra as a subjoining consonant; Bengali also has a subjoining ya.</summary>
    [Test]
    public void SubjoiningConsonantsAreScriptSpecific() => Gen.Byte.Sample(static seed =>
    {
        for (var block = 0x0900; block <= 0x0D00; block += 0x80)
        {
            var offset = seed % 0x80;
            var character = block + offset;
            if (IndicData.IsRa(character) != (offset == 0x30) || IndicData.IsSubjoiningConsonant(character) != (offset == 0x30 || character == 0x09AF)
                || IndicData.BaseIsFirstConsonant(character) != (block is 0x0C00 or 0x0C80))
            {
                return false;
            }

            if (IndicData.CategoryOf(block + 0x30) != IndicCategory.Consonant || IndicData.CategoryOf(block + 0x4D) != IndicCategory.Halant)
            {
                return false;
            }
        }

        return !IndicData.IsRa(0x30) && !IndicData.IsSubjoiningConsonant(0x30) && !IndicData.IsRa(0x1030) && IndicData.BaseIsFirstConsonant(0x0C95);
    });

    /// <summary>Pre-base signs are script-specific. Devanagari extension letters are not ordinary vowel signs.</summary>
    [Test]
    public void PreBaseSignsAndExtensions() => Gen.Byte.Sample(static seed =>
    {
        ReadOnlySpan<int> before = [0x093F, 0x094E, 0x09BF, 0x09C7, 0x09C8, 0x0A3F, 0x0BC6, 0x0BC7, 0x0BC8, 0x0D46, 0x0D47, 0x0D48];
        for (var block = 0x0900; block <= 0x0D00; block += 0x80)
        {
            for (var slot = 0x3E; slot <= 0x4E; slot++)
            {
                var scalar = block + slot;
                if ((IndicData.CategoryOf(scalar) == IndicCategory.MatraBefore) != before.Contains(scalar))
                {
                    return false;
                }
            }
        }

        return IndicData.CategoryOf(seed) == IndicCategory.Other && IndicData.CategoryOf(0x0972 + (seed % 0x06)) == IndicCategory.Vowel
            && IndicData.CategoryOf(0x0979 + (seed % 0x07)) == IndicCategory.Consonant && IndicData.CategoryOf(0x0978) == IndicCategory.Other
            && IndicData.CategoryOf(0x094F) == IndicCategory.Other && IndicData.CategoryOf(0x200C) == IndicCategory.NonJoiner && IndicData.CategoryOf(0x200D) == IndicCategory.Joiner;
    });

    /// <summary>Every split produces the same canonically decomposed text as the original vowel sign.</summary>
    [Test]
    public void SplitSignsAreCanonicallyEquivalent() => Gen.Byte.Sample(static seed =>
    {
        ReadOnlySpan<int> signs = [0x09CB, 0x09CC, 0x0B4B, 0x0B4C, 0x0BCA, 0x0BCB, 0x0BCC, 0x0D4A, 0x0D4B, 0x0D4C, 0x0DDA, 0x0DDC, 0x0DDD, 0x0DDE];
        foreach (var sign in signs)
        {
            if (!IndicData.TrySplitVowelSign(sign, out var first, out var second)
                || string.Concat(char.ConvertFromUtf32(first), char.ConvertFromUtf32(second)).Normalize(NormalizationForm.FormD) != char.ConvertFromUtf32(sign).Normalize(NormalizationForm.FormD))
            {
                return false;
            }
        }

        return !IndicData.TrySplitVowelSign(seed, out var left, out var right) && left == 0 && right == 0;
    });
}
