// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks private-use character replacement against the selected encoding's glyph names.</summary>
public sealed class PuaSymbolsFuzzTests
{
    /// <summary>Both standard names and alternate family names select their own encoding, never another family's.</summary>
    [Test]
    public void SymbolPageUsesItsEncoding() => Gen.Byte.Sample(static code =>
    {
        var resources = new PdfFontResources();
        const string unrelated = "Other";
        if (PuaSymbols.KindOf("AlternateSYMBOL", StandardFont.Helvetica) != PuaRemap.Symbol
            || PuaSymbols.KindOf("AlternateDINGBATS", StandardFont.Helvetica) != PuaRemap.Dingbats
            || PuaSymbols.KindOf(unrelated, StandardFont.Symbol) != PuaRemap.Symbol
            || PuaSymbols.KindOf(unrelated, StandardFont.ZapfDingbats) != PuaRemap.Dingbats || PuaSymbols.KindOf(unrelated, StandardFont.Helvetica) != PuaRemap.None)
        {
            return false;
        }

        foreach (var remap in Enum.GetValues<PuaRemap>())
        {
            var encoding = remap == PuaRemap.Symbol ? FontEncoding.Symbol : FontEncoding.ZapfDingbats;
            var input = (char)(0xF000 + code);
            var expected = code >= 0x20 && remap != PuaRemap.None
                ? GlyphNameText.TextOf(resources, FontEncodings.GetGlyphName(encoding, code), remap == PuaRemap.Dingbats)
                : null;
            expected ??= input.ToString();
            char[] output = [input, 'x'];
            if (PuaSymbols.Apply(resources, remap, output, output.Length) != output.Length || output[0] != input
                || PuaSymbols.Apply(resources, remap, output, 1) != expected.Length || !output.AsSpan(0, expected.Length).SequenceEqual(expected))
            {
                return false;
            }

            output[0] = '\uF100';
            if (PuaSymbols.Apply(resources, remap, output, 1) != 1 || output[0] != '\uF100')
            {
                return false;
            }
        }

        return true;
    });
}
