// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Khmer subscript masks, pre-base movement and the split vowel list.</summary>
public sealed class KhmerShaperFuzzTests
{
    /// <summary>A coeng-ro pair moves before the base with the pre-base feature; subsequent subscripts retain their clusters.</summary>
    [Test]
    public void SubscriptsAndVowelsMoveWithinTheirSyllable() => Gen.Byte.Sample(static seed =>
    {
        var consonant = 0x1780 + (seed % 0x10);
        var vowel = 0x17C1 + (seed % 0x03);
        int[] original = ['x', consonant, 0x17D2, 0x179A, 0x17D2, consonant, vowel, 0x17DD, 0x200D, 0x200C, 'y'];
        using var run = GlyphBufferFuzzTests.Run(original);
        KhmerShaper.Reorder(run);
        if (!GlyphBufferFuzzTests.Matches(run, 'x', vowel, 0x17D2, 0x179A, consonant, 0x17D2, consonant, 0x17DD, 0x200D, 0x200C, 'y'))
        {
            return false;
        }

        foreach (var record in run.Items)
        {
            if (original[record.Cluster] != record.CodePoint || ((record.Mask & ShapeMasks.Pref) != 0) != (record.Cluster is 0x02 or 0x03)
                || ((record.Mask & ShapeMasks.Cfar) != 0) != (record.Cluster is >= 0x04 and <= 0x09))
            {
                return false;
            }
        }

        using var broken = GlyphBufferFuzzTests.Run(consonant, 0x17D2, 0x17DD, 0x17D2);
        KhmerShaper.Reorder(broken);
        using var longRun = GlyphBufferFuzzTests.Run(consonant, 0x17D2, consonant, 0x17D2, consonant, 0x17D2, consonant, 0x17D2, 0x179A);
        KhmerShaper.Reorder(longRun);
        return GlyphBufferFuzzTests.Matches(broken, consonant, 0x17D2, 0x17DD, 0x17D2) && longRun.Items[^1].CodePoint == 0x179A;
    });

    /// <summary>Exactly the five split vowels gain the pre-base sign, keeping the original sign as their second component.</summary>
    [Test]
    public void OnlyAroundVowelsSplit() => Gen.Byte.Sample(static seed =>
    {
        ReadOnlySpan<int> split = [0x17BE, 0x17BF, 0x17C0, 0x17C4, 0x17C5];
        for (var i = 0; i <= byte.MaxValue; i++)
        {
            var code = 0x1700 | ((seed + i) & byte.MaxValue);
            if (KhmerShaper.TrySplitVowel(code, out var pre, out var post) != split.Contains(code) || pre != 0x17C1 || post != code)
            {
                return false;
            }
        }

        return true;
    });
}
