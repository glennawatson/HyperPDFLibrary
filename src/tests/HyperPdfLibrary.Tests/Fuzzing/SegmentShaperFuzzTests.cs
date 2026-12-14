// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph selection and source clusters across composition, vowel splitting and script-specific reordering.</summary>
public sealed class SegmentShaperFuzzTests
{
    /// <summary>A composed or split syllable retains the cluster of the original character, regardless of the width of each glyph.</summary>
    [Test]
    public void ComposedAndSplitGlyphsRetainTheirCluster() => Gen.Byte.Sample(static width =>
    {
        foreach (var example in new[]
        {
            new Spelling("가", "가"), new Spelling("ำ", "ํา"), new Spelling("ຳ", "ໍາ"),
            new Spelling("ো", "ো"), new Spelling("ො", "ො"), new Spelling("ើ", "េើ"),
            new Spelling("က", "က"), new Spelling("ཀ", "ཀ"), new Spelling("ᠠ", "ᠠ"),
        })
        {
            var fixture = new ShapingFixture();
            foreach (var letter in example.Output.Distinct())
            {
                _ = fixture.AddMapped(letter, letter, width + 1);
            }

            var shaped = fixture.Shape(example.Input);
            if (shaped.Letters != example.Output || Array.Exists(shaped.Glyphs, static glyph => glyph.Cluster != 0))
            {
                throw new InvalidOperationException($"Expected {example.Output} at cluster zero for {example.Input}, got {shaped.Letters} at {shaped.Clusters}.");
            }
        }

        return true;
    });

    /// <summary>A formatting character is removed even when the font has a glyph for it; RTL brackets use a mirror only when present.</summary>
    [Test]
    public void MirroringUsesAvailableGlyphs() => Gen.Select(Gen.Bool, Gen.Bool).Sample(static (hasMirror, hasIgnorable) =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("(א");
        if (hasMirror)
        {
            _ = fixture.Add(')');
        }

        if (hasIgnorable)
        {
            _ = fixture.Add('\u200D');
        }

        var options = PdfShapingOptions.Default with { Direction = PdfTextDirection.RightToLeft };
        var result = fixture.Shape("א\u200D(", options);
        return result.RightToLeft && result.Letters == (hasMirror ? ")א" : "(א");
    });

    /// <summary>One run of characters and the expected glyphs in the test font.</summary>
    /// <param name="Input">The source text.</param>
    /// <param name="Output">The letters naming the expected glyphs.</param>
    private sealed record Spelling(string Input, string Output);
}
