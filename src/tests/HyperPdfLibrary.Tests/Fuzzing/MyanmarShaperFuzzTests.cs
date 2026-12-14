// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Myanmar syllable boundaries, kinzi, medials and attached variation selectors.</summary>
public sealed class MyanmarShaperFuzzTests
{
    /// <summary>Kinzi follows the base. Pre-vowels and medial ra precede it, without losing their selectors.</summary>
    [Test]
    public void SyllablePositionsKeepClusters() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, kinzi) =>
    {
        var consonant = 0x1000 + (seed % 0x04);
        var ra = new[] { 0x1004, 0x101B, 0x105A }[seed % 0x03];
        var selector = 0xFE00 + (seed & 0x0F);
        var prefix = kinzi ? new[] { ra, 0x103A, 0x1039 } : [];
        int[] codes = ['x', .. prefix, consonant, 0x103C, 0x1031, selector, 0x1084, 0x102F, 0x1036, 0x1030, 0x103B, 0x1037, 0x200C, 0x200D, 'y'];
        using var run = GlyphBufferFuzzTests.Run(codes);
        MyanmarShaper.Reorder(run);
        return GlyphBufferFuzzTests.Matches(run, ['x', 0x1084, 0x1031, selector, 0x103C, consonant, .. prefix, 0x1036, 0x102F, 0x1030, 0x103B, 0x1037, 0x200C, 0x200D, 'y'])
            && Array.TrueForAll(run.Items.ToArray(), g => g.CodePoint == codes[g.Cluster]);
    });

    /// <summary>Stacked bases stay together; partial kinzi and lone viramas do not consume the next syllable.</summary>
    [Test]
    public void KinziAndViramaBoundaries() => Gen.Byte.Sample(static seed =>
    {
        var baseCode = new[] { 0x1000, 0x101B, 0x1021, 0x1040, 0x25CC }[seed % 0x05];
        foreach (var suffix in new int[][] { [], [0x1039], [0x1039, 0x1036], [0x1039, baseCode], [0x103A], [0x103A, 0x1039, 'x'] })
        {
            int[] codes = [0x101B, .. suffix];
            using var run = GlyphBufferFuzzTests.Run(codes);
            MyanmarShaper.Reorder(run);
            if (!GlyphBufferFuzzTests.Matches(run, codes))
            {
                return false;
            }
        }

        using var broken = GlyphBufferFuzzTests.Run(0x103A, 0x1031, 0x101B, 0x103A, 0x103A, baseCode);
        MyanmarShaper.Reorder(broken);
        return GlyphBufferFuzzTests.Matches(broken, 0x103A, 0x1031, 0x101B, 0x103A, 0x103A, baseCode)
            && MyanmarShaper.CategoryOf(0x0FFF) == MyanmarCategory.Other && MyanmarShaper.CategoryOf(0x10A0) == MyanmarCategory.Other;
    });
}
