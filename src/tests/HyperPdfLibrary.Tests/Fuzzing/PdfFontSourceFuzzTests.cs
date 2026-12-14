// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font collection selection, standalone extraction, metrics, style flags and licensing.</summary>
public sealed class PdfFontSourceFuzzTests
{
    /// <summary>The requested face, not the collection's first face, supplies its style, metrics, outline format and glyph mappings.</summary>
    [Test]
    public void FaceMetricsAndStandaloneFile() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, bold, vertical) =>
    {
        const int noSubset = 0x100;
        var first = TestFont.Create(0, null, !bold, !vertical);
        var next = TestFont.Create(noSubset, null, bold, vertical);
        var file = TestFontCollection.Create(first, next);
        var result = PdfFontSource.OpenStyle(file, bold, false);
        if (!result.IsEmbeddable || result.Source is not { } source || result.Refusal is not null || source.FaceIndex != 1 || source.FaceCount != sizeof(ushort)
            || source.IsBold != bold || source.IsItalic || source.IsFixedPitch || source.EmbeddingFlags != noSubset || source.CanSubset || source.HasVerticalMetrics != vertical
            || source.Outlines != PdfFontOutlines.TrueType || source.UnitsPerEm != TestFont.UnitsPerEm || !FuzzInputs.Near(source.Ascent, TestFont.Ascender)
            || !FuzzInputs.Near(source.Descent, TestFont.Descender) || source.FamilyName != TestFont.Family || source.PostScriptName.Length == 0)
        {
            return false;
        }

        var ch = TestFont.Characters[seed % TestFont.Characters.Length];
        var glyph = source.GetGlyph(ch);
        var standalone = PdfFontSource.OpenOrThrow(source.GetStandaloneFontFile());
        return source.HasGlyph(ch) && source.HasGlyph(new Rune(ch)) && !source.HasGlyph(0x10FFFF) && glyph == TestFont.GlyphOf(ch)
            && source.GlyphCount == TestFont.Characters.Length + 1 && standalone.GetGlyph(ch) == glyph && standalone.FaceIndex == 0 && standalone.FaceCount == 1
            && FuzzInputs.Near(standalone.GetAdvance(glyph), TestFont.AdvanceOf(ch)) && PdfFontSource.OpenOrThrow(file, 1).PostScriptName == source.PostScriptName
            && source.GetDesignVerticalAdvance(glyph) == (vertical ? TestFont.VerticalAdvanceOf(ch) : source.UnitsPerEm)
            && source.GetTopSideBearing(glyph) == (vertical ? TestFont.TopSideBearing : 0)
            && ReferenceEquals(PdfFontSource.OpenOrThrow(next).GetStandaloneFontFile(), next);
    });

    /// <summary>Missing outlines or required metrics stop embedding, and a damaged retained directory cannot invent a glyph.</summary>
    [Test]
    public void MissingFaceTablesCannotSupplyGlyphs() => Gen.Byte.Sample(static seed =>
    {
        var bytes = TestFont.Create();
        var source = PdfFontSource.OpenOrThrow(bytes);
        var font = source.Font;
        foreach (var missing in new[] { SfntTags.Loca, SfntTags.Glyf, SfntTags.Maxp })
        {
            var reduced = font.Write([.. font.Entries().Where(entry => entry.Tag != missing)]);
            if (PdfFontSource.Open(reduced) is not { Source: null, Refusal.Length: > 0 })
            {
                return false;
            }
        }

        bytes.AsSpan(0, sizeof(uint)).Fill(byte.MaxValue);
        return source.GetGlyph(seed) == 0;
    });

    /// <summary>A restricted face is skipped during style selection. Variable and CFF2 fonts report refusal rather than producing unusable fonts.</summary>
    [Test]
    public void RefusalDoesNotHideOtherFaces() => Gen.Select(Gen.Bool, Gen.Byte).Sample(static (bold, seed) =>
    {
        var bad = TestFont.Create(0x02, null, bold);
        var good = TestFont.Create(0, null, bold);
        var file = TestFontCollection.Create(bad, good);
        foreach (var tag in new[] { "CFF2", "fvar" })
        {
            if (PdfFontSource.Open(TestCffFont.Create(new() { ExtraTables = [tag] })).IsEmbeddable)
            {
                return false;
            }
        }

        foreach (var weight in new[] { false, true })
        {
            foreach (var italic in new[] { false, true })
            {
                var rejected = PdfFontSource.OpenStyle([seed], weight, italic);
                if (rejected.IsEmbeddable || string.IsNullOrEmpty(rejected.Refusal))
                {
                    return false;
                }
            }
        }

        return PdfFontSource.OpenStyle(file, bold, false).Source?.FaceIndex == 1 && !PdfFontSource.OpenStyle(file, bold, true).IsEmbeddable
            && !PdfFontSource.OpenStyle(good, !bold, false).IsEmbeddable && !PdfFontSource.Open(file, -1).IsEmbeddable;
    });
}
