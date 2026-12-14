// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Sinhala syllable boundaries and pre-base vowel placement.</summary>
public sealed class UniversalShaperFuzzTests
{
    /// <summary>Consonant stacks, joiners and final signs stay in order while the pre-base vowel moves to its own syllable's front.</summary>
    [Test]
    public void SinhalaReorderingPreservesStacks() => Gen.Byte.Sample(static seed =>
    {
        var consonant = 0x0D9A + (seed % 0x20);
        var independent = 0x0D85 + (seed % 0x10);
        var pre = (seed & 1) == 0 ? 0x0DD9 : 0x0DDB;
        foreach (var stack in new int[][] { [0x0DCA, consonant], [0x0DCA, 0x200D, consonant], [0x0DCA, 0x200C, consonant], [0x0DCA], [0x0DCA, 0x200D] })
        {
            int[] codes = ['x', consonant, .. stack, 0x0DCF, 0x0DF2, 0x0DF3, 0x200D, 0x200C, 0x0D81, pre, independent, 0x0DD9, 'y'];
            using var run = GlyphBufferFuzzTests.Run(codes);
            UniversalShaper.ReorderSinhala(run);
            if (!GlyphBufferFuzzTests.Matches(run, ['x', pre, consonant, .. stack, 0x0DCF, 0x0DF2, 0x0DF3, 0x200D, 0x200C, 0x0D81, 0x0DD9, independent, 'y'])
                || !Array.TrueForAll(run.Items.ToArray(), g => g.CodePoint == codes[g.Cluster]))
            {
                return false;
            }
        }

        using var final = GlyphBufferFuzzTests.Run(0x0DC6, 0x0DCA, 0x0E00, 0x0DC6, 0x0DCA, 1);
        UniversalShaper.ReorderSinhala(final);
        return GlyphBufferFuzzTests.Matches(final, 0x0DC6, 0x0DCA, 0x0E00, 0x0DC6, 0x0DCA, 1);
    });
}
