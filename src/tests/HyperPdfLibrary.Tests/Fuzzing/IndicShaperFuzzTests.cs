// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Indic syllable-local positioning with and without font-supplied forms.</summary>
public sealed class IndicShaperFuzzTests
{
    /// <summary>Both joining controls stay in the syllable but are hidden when glyphs are emitted.</summary>
    [Test]
    public void ControlsKeepTheirDistinctFlags() => Gen.Bool.Sample(static join =>
    {
        using var run = GlyphBufferFuzzTests.Run(0x0915, 0x094D, join ? 0x200D : 0x200C, 0x0915);
        IndicShaper.Prepare(run);
        var item = run.Items[sizeof(ushort)];
        return item.Flags == (GlyphFlags.Hidden | (join ? GlyphFlags.Joiner : GlyphFlags.NonJoiner)) && item.Syllable == run.Items[0].Syllable;
    });

    /// <summary>Reph, half and conjunct choices do not depend on neighbouring syllables or the position of a word.</summary>
    [Test]
    public void SyllablesUseTheirOwnFontFeatures() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (seed, reph, half, conjunct) =>
    {
        var fixture = IndicShapingTests.Fixture(reph, half, conjunct);
        _ = fixture.Add(' ');
        var copies = 1 + (seed % sizeof(uint));
        var source = string.Join(' ', Enumerable.Repeat("र्किं क्त क्ष", copies));
        var rephWord = reph ? "ikRn" : "irhkn";
        var halfWord = half ? "Ht" : "kht";
        var conjunctWord = half ? "Hs" : "khs";
        if (conjunct)
        {
            conjunctWord = "K";
        }

        return fixture.Shape(source).Letters == string.Join(' ', Enumerable.Repeat($"{rephWord} {halfWord} {conjunctWord}", copies));
    });
}
