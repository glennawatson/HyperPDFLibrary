// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks embedded font signature fallback when the descriptor key disagrees with the font bytes.</summary>
public sealed class EmbeddedFontLoaderFuzzTests
{
    /// <summary>Reading the same program under different keys preserves its format and glyph count.</summary>
    [Test]
    public void ProgramSignatureSurvivesWrongKey() => Gen.Byte.Sample(
        static seed =>
    {
        var type1 = TestFontPrograms.Type1(out var split);
        var compact = TestFontPrograms.Cff();
        var truetype = TestFont.Create();
        foreach (var key in Enum.GetValues<FontFileKind>())
        {
            if (EmbeddedFontLoader.Parse(type1, key, split) is not Type1Program { GlyphCount: > 0 }
                || EmbeddedFontLoader.Parse(compact, key, 0) is not CffProgram { GlyphCount: > 0 }
                || EmbeddedFontLoader.Parse(truetype, key, 0) is not TrueTypeProgram { GlyphCount: > 0 }
                || EmbeddedFontLoader.Parse([seed], key, 0) is not null)
            {
                return false;
            }
        }

        return EmbeddedFontLoader.Parse([0x80, 1, seed, 0], FontFileKind.None, 0) is null
            && EmbeddedFontLoader.Parse([(byte)'%', seed, 0, 0], FontFileKind.None, 0) is null;
    },
        iter: sizeof(uint));
}
