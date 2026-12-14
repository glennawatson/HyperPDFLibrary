// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.CMaps;
using HyperPdfLibrary.Fonts.Data;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the precedence of named, symbolic and Unicode glyphs in simple font substitutes.</summary>
public sealed class SubstituteGlyphMapperFuzzTests
{
    /// <summary>An unknown difference can use ToUnicode, a known name takes precedence, and .notdef falls back to space.</summary>
    [Test]
    public void DifferencesPreferNamesToUnicode() => Gen.Byte.Sample(static seed =>
    {
        var resources = new PdfFontResources();
        using var face = new SubstituteFace(new SystemFontMatcherFuzzTests.Face("System"), false);
        var differences = new byte[]?[FontEncodings.CodeCount];
        differences['A'] = "MissingTestGlyph"u8.ToArray();
        differences['B'] = "MissingTestGlyph"u8.ToArray();
        differences['C'] = ".notdef"u8.ToArray();
        differences['D'] = "uni00410042"u8.ToArray();
        var unicode = ToUnicodeMap.Parse("2 beginbfchar <41> <0045> <44> <0046> endbfchar"u8);
        var encoding = new SimpleEncoding(FontEncoding.None, differences);
        var mapped = SubstituteGlyphMapper.Map(resources, face, encoding, FontEncoding.None, false, unicode);
        var plain = SubstituteGlyphMapper.Map(resources, face, encoding, FontEncoding.None, false, null);
        var symbols = SubstituteGlyphMapper.Map(resources, face, new(FontEncoding.None, null), FontEncoding.Symbol, false, null);
        var namedSymbols = SubstituteGlyphMapper.Map(resources, face, encoding, FontEncoding.Symbol, true, null);
        return mapped.Glyphs['A'] == 'E' && plain.Glyphs['A'] == SimpleGlyphMap.NoGlyph && mapped.Glyphs['B'] == SimpleGlyphMap.NoGlyph
            && mapped.Glyphs['C'] == ' ' && mapped.Glyphs['D'] == 'A' && mapped.Texts['D'] == "AB"
            && symbols.Glyphs[seed] == face.GetSymbolGlyph(seed) && namedSymbols.Glyphs['A'] == SimpleGlyphMap.NoGlyph;
    });

    /// <summary>The first copy wins even if two callers build the same encoding, and returned copies never share writable arrays.</summary>
    [Test]
    public void CachedSymbolMapsAreIndependent() => Gen.Byte.Sample(static seed =>
    {
        var resources = new PdfFontResources();
        using var face = new SubstituteFace(new SystemFontMatcherFuzzTests.Face("System"), true);
        var encoding = new SimpleEncoding(FontEncoding.Symbol, null);
        var key = new SubstituteMapKey(encoding.Base, FontEncoding.Symbol, true);
        var first = SubstituteGlyphMapper.Map(resources, face, encoding, key.SymbolEncoding, true, null);
        var original = first.Glyphs[seed];
        first.Glyphs[seed] = -1 - original;
        face.Maps.Add(key, first);
        var again = SubstituteGlyphMapper.Map(resources, face, encoding, key.SymbolEncoding, true, null);
        return again.Glyphs[seed] == original && !ReferenceEquals(again.Glyphs, first.Glyphs)
            && again.Glyphs['A'] == face.GetSymbolGlyph('A');
    });
}
