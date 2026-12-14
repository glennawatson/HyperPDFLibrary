// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the distinction between built-in Type 1 encoding, named overrides and Unicode-derived glyph names.</summary>
public sealed class Type1GlyphMapperFuzzTests
{
    /// <summary>The same encoded names resolve to the same glyphs in a Type 1 font and its CFF equivalent.</summary>
    [Test]
    public void NamesOverrideBuiltInCodes() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, symbolic) =>
    {
        var type1 = TestFontPrograms.Type1(out var clear);
        if (!Type1Program.TryParse(type1, clear, out var first) || !CffProgram.TryParse(TestFontPrograms.Cff(), out var second)
            || !TrueTypeProgram.TryParse(TestFont.Create(), out var trueType))
        {
            return false;
        }

        var code = seed % (byte.MaxValue - sizeof(ulong));
        var differences = new byte[]?[FontEncodings.CodeCount];
        differences[code] = "B"u8.ToArray();
        differences[code + 1] = ".notdef"u8.ToArray();
        differences[code + 0x02] = "space"u8.ToArray();
        differences[code + 0x03] = "uni0041"u8.ToArray();
        differences[code + 0x04] = "UnlistedName"u8.ToArray();
        differences[code + 0x05] = "a1"u8.ToArray();
        var custom = new SimpleEncoding(FontEncoding.None, differences);
        var resources = new PdfFontResources();
        foreach (var program in new FontProgram[] { first, second })
        {
            var builtin = Type1GlyphMapper.Map(resources, program, new(FontEncoding.None, null), true, false);
            var named = Type1GlyphMapper.Map(resources, program, custom, symbolic, true);
            if (builtin.Glyphs['A'] != program.GetGlyphByName("A"u8) || builtin.Texts['A'] != "A" || builtin.Glyphs[0] != 0
                || named.Glyphs[code] != program.GetGlyphByName("B"u8) || named.Texts[code] != "B" || named.Texts[code + 0x03] != "A"
                || named.Texts[code + 0x04] is not null || named.Texts[code + 0x05] != "✁")
            {
                return false;
            }

            if (!symbolic && (named.Glyphs[code + 0x03] != program.GetGlyphByName("A"u8) || named.Texts[code + 1] != " " || named.Texts[code + 0x02] != " "))
            {
                return false;
            }
        }

        return Type1GlyphMapper.NameIndex(trueType, "A"u8) == trueType.LookupPostName("A"u8);
    });
}
