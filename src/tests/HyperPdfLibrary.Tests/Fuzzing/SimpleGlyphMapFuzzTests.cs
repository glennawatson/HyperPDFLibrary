// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph number sentinels and the independent arrays of a copied font encoding.</summary>
public sealed class SimpleGlyphMapFuzzTests
{
    /// <summary>Neither an unmapped code nor glyph zero denotes a usable glyph. A copy keeps the glyphs and text it started with.</summary>
    [Test]
    public void OnlyPositiveGlyphIdsCount() => Gen.Select(Gen.Byte, Gen.Char).Sample(static (code, character) =>
    {
        var map = new SimpleGlyphMap();
        if (map.HasAnyGlyph() || Array.Exists(map.Glyphs, static glyph => glyph != SimpleGlyphMap.NoGlyph))
        {
            return false;
        }

        map.Glyphs[code] = 0;
        if (map.HasAnyGlyph())
        {
            return false;
        }

        var text = character.ToString();
        map.Glyphs[code] = code + 1;
        map.Texts[code] = text;
        var copy = map.Copy();
        map.Glyphs[code] = 0;
        map.Texts[code] = null;
        return !map.HasAnyGlyph() && copy.HasAnyGlyph() && copy.Glyphs[code] == code + 1 && copy.Texts[code] == text;
    });
}
