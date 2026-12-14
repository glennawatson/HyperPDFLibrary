// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.CMaps;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph lookup through Unicode, Mac Roman and symbol cmaps with and without PDF encoding differences.</summary>
public sealed class TrueTypeGlyphMapperFuzzTests
{
    /// <summary>Named glyphs without a cmap count from FirstChar, but an invalid FirstChar assigns nothing.</summary>
    [Test]
    public void FirstCharMustBeAByte() => Gen.Byte.Sample(static first =>
    {
        var font = PdfFontSource.OpenOrThrow(TestFont.Create()).Font;
        var post = font.Tables.Single(static entry => entry.Tag == SfntTags.Post);
        BinaryPrimitives.WriteUInt32BigEndian(font.Data.AsSpan(post.Offset), 0x00010000);
        var cmap = font.Data.AsSpan().IndexOf("cmap"u8);
        "xxxx"u8.CopyTo(font.Data.AsSpan(cmap));
        if (!TrueTypeProgram.TryParse(font.Data, out var program))
        {
            return false;
        }

        var resources = new PdfFontResources();
        var encoding = new SimpleEncoding(FontEncoding.WinAnsi, null);
        var valid = TrueTypeGlyphMapper.Map(resources, program, encoding, FontFlags.Nonsymbolic, null, first);
        var invalid = TrueTypeGlyphMapper.Map(resources, program, encoding, FontFlags.Nonsymbolic, null, first + FontEncodings.CodeCount);
        return valid.Glyphs[first] == 0x03 && !invalid.Glyphs.AsSpan().ContainsAnyExcept(SimpleGlyphMap.NoGlyph);
    });

    /// <summary>The symbol cmap selects glyphs while an accompanying Mac cmap supplies the built-in text names.</summary>
    [Test]
    public void MacAndSymbolTablesServeDifferentRoles() => Gen.Byte.Sample(static seed =>
    {
        var code = (byte)('A' + (seed % ('Z' - 'A' + 1)));
        byte[] cmap = [0, 0, 0, 0x02, 0, 1, 0, 0, 0, 0, 0, 0x14, 0, 0x03, 0, 0, 0, 0, 0, 0x14, 0, 0x06, 0, 0x0C, 0, 0, 0, code, 0, 1, 0, 1];
        if (!TrueTypeProgram.TryParse(TestCompositeFont.Create([], true, cmap), out var program))
        {
            return false;
        }

        var map = TrueTypeGlyphMapper.Map(new(), program, new(FontEncoding.None, null), FontFlags.Symbolic, null, 0);
        var differences = new byte[]?[FontEncodings.CodeCount];
        differences[code] = "space"u8.ToArray();
        var named = TrueTypeGlyphMapper.Map(new(), program, new(FontEncoding.Standard, differences), FontFlags.Symbolic, null, 0);
        return map.Glyphs[code] == 1 && map.Texts[code] == ((char)code).ToString() && named.Glyphs[code] == 1 && named.Texts[code] == " ";
    });

    /// <summary>Built-in symbolic byte codes use the first supported map with a glyph, otherwise the byte itself.</summary>
    [Test]
    public void BuiltInSymbolicMapping() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (code, present) =>
    {
        foreach (var platform in new[] { -1, 0, 1, 0x03 })
        {
            var glyph = present ? 1 : 0;
            var program = MakeProgram(platform, code, glyph);
            if (program is null)
            {
                return false;
            }

            var map = TrueTypeGlyphMapper.Map(new(), program, new(FontEncoding.None, null), FontFlags.Symbolic, null, 0);
            var identity = platform < 0 || (platform != 1 && !present);
            if (map.Glyphs[code] != (identity ? code : glyph) || map.Glyphs[(byte)~code] != (identity ? (byte)~code : 0))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Named encoding differences and ToUnicode fallback use the same glyph as a direct lookup of the original character.</summary>
    [Test]
    public void NamedMappingsAndUnicodeFallback() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, symbolic) =>
    {
        const byte letter = (byte)'A';
        var resources = new PdfFontResources();
        var differences = new byte[]?[FontEncodings.CodeCount];
        differences[0] = ".notdef"u8.ToArray();
        differences[1] = "Unlisted"u8.ToArray();
        differences[sizeof(ushort)] = "uni0041"u8.ToArray();
        differences[sizeof(uint)] = "uni4E00"u8.ToArray();
        var unicode = ToUnicodeMap.Parse("beginbfchar <01> <0041> endbfchar"u8);
        foreach (var platform in new[] { -1, 0, 1, 0x03 })
        {
            var program = MakeProgram(platform, letter, 1);
            if (program is null)
            {
                return false;
            }

            var named = TrueTypeGlyphMapper.Map(resources, program, new(FontEncoding.None, differences), FontFlags.Nonsymbolic, unicode, seed);
            if (named.Glyphs[letter] != (platform < 0 ? 0 : 1) || named.Glyphs[1] != (platform == 0 ? 1 : 0)
                || named.Glyphs[sizeof(ushort)] != (platform is 0 or 1 ? 1 : 0))
            {
                return false;
            }

            foreach (var encoding in new[] { FontEncoding.MacRoman, FontEncoding.WinAnsi })
            {
                var plain = TrueTypeGlyphMapper.Map(resources, program, new(encoding, null), symbolic ? FontFlags.Symbolic : FontFlags.None, null, seed);
                if (plain.Glyphs[letter] != (platform < 0 ? 0 : 1))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Builds a two-glyph font with a single format-six cmap entry or with no cmap.</summary>
    /// <param name="platform">Zero for Unicode, one for Mac, three for Windows Symbol, or negative for no cmap.</param>
    /// <param name="code">The byte to map.</param>
    /// <param name="glyph">The glyph number.</param>
    /// <returns>The font program.</returns>
    private static TrueTypeProgram? MakeProgram(int platform, byte code, int glyph)
    {
        byte[] cmap = [0, 0, 0, 1, 0, (byte)platform, 0, 0, 0, 0, 0, 0x0C, 0, 0x06, 0, 0x0C, 0, 0, 0, 0, 0, 1, 0, (byte)glyph];
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(0x12), code);
        return TrueTypeProgram.TryParse(TestCompositeFont.Create([], true, platform < 0 ? null : cmap), out var font) ? font : null;
    }
}
