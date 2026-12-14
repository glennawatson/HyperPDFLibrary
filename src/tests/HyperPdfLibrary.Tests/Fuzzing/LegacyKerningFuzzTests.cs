// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both sides of a sampled legacy kerning pair in a run.</summary>
public sealed class LegacyKerningFuzzTests
{
    /// <summary>Only adjacent glyphs with the listed pair receive the signed advance adjustment.</summary>
    [Test]
    public void AdjustsOnlyTheListedPair() => Gen.Select(Gen.Byte, Gen.Short).Sample(static (seed, value) =>
    {
        var first = 1 + seed;
        var last = first + 1;
        var kern = ShapingFontBuilder.KernTable(first, last, value);
        using var buffer = new GlyphBuffer(sizeof(uint));
        foreach (var glyph in new[] { first - 1, first, last, last + 1 })
        {
            buffer.Add(new(glyph, 0, 'a'));
        }

        buffer.BeginPositions();
        LegacyKerning.Apply(kern, buffer);
        var positions = buffer.Positions;
        return positions[0].XAdvance == 0 && positions[1].XAdvance == value && positions[^sizeof(ushort)].XAdvance == 0 && positions[^1].XAdvance == 0;
    });
}
