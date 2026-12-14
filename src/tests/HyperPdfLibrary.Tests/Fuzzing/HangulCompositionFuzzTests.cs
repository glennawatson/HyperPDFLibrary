// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Hangul syllable calculation against Unicode canonical composition and font glyph availability.</summary>
public sealed class HangulCompositionFuzzTests
{
    /// <summary>Both decomposed and partly composed jamo join only if the resulting syllable is in the font.</summary>
    [Test]
    public void JoiningMatchesCanonicalForm() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (l, v, t) =>
    {
        const int leads = 19;
        const int vowels = 21;
        const int trails = 27;
        var lead = (char)(0x1100 + (l % leads));
        var vowel = (char)(0x1161 + (v % vowels));
        var trail = (char)(0x11A8 + (t % trails));
        var pair = $"{lead}{vowel}".Normalize(NormalizationForm.FormC)[0];
        var triple = $"{lead}{vowel}{trail}".Normalize(NormalizationForm.FormC)[0];
        var file = new ShapingFontBuilder();
        _ = file.AddGlyph(pair, 1);
        var partial = PdfFontSource.OpenOrThrow(file.Build());
        _ = file.AddGlyph(triple, 1);
        var source = PdfFontSource.OpenOrThrow(file.Build());
        return HangulComposition.TryCompose(source, [lead, vowel], 0, out var lv, out var used) && lv == pair && used == sizeof(ushort)
            && HangulComposition.TryCompose(source, [lead, vowel, trail], 0, out var lvt, out used) && lvt == triple && used == 0x03
            && HangulComposition.TryCompose(source, [pair, trail], 0, out lvt, out used) && lvt == triple && used == sizeof(ushort)
            && !HangulComposition.TryCompose(partial, [pair, trail], 0, out _, out used) && used == 0
            && !HangulComposition.TryCompose(source, [pair, lead], 0, out _, out _) && !HangulComposition.TryCompose(source, [triple], 0, out _, out _)
            && !HangulComposition.TryCompose(source, [lead], 0, out _, out _) && !HangulComposition.TryCompose(source, [lead, trail], 0, out _, out _);
    });
}
