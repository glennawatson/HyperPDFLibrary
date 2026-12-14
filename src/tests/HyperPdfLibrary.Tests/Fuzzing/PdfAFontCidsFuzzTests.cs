// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks composite font glyph presence, widths and CIDSet bit numbering against small known font programs.</summary>
public sealed class PdfAFontCidsFuzzTests
{
    /// <summary>The maximum number of nonzero CIDs represented by the test bit set.</summary>
    private const int LastCid = 7;

    /// <summary>The text units in one em of the generated TrueType font.</summary>
    private const int TextUnits = 1000;

    /// <summary>The declared bitmap must include all nonzero CIDs, independently of whether bit zero is set.</summary>
    [Test]
    public void TrueTypeBitSetMatchesMappedGlyphs() =>
        Gen.Select(Gen.Int[1, LastCid], Gen.Byte.Array[1, LastCid], Gen.Bool, Gen.Byte).Sample(static (count, entries, mapped, bitmap) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var advances = Enumerable.Range(0, count).ToArray();
            var tables = new PdfATrueTypeTables(TextUnits, advances, count, null, []);
            var map = mapped ? Array.ConvertAll(entries, static value => (int)value) : null;
            var use = new PdfAFontUse(document.Catalog, PdfAFontKind.Type0, PdfACidCodes.IdentityCodes);
            var font = new PdfAGlyphFont(use, new(true, true) { TrueType = tables }, document.Objects) { CidToGid = map, Codes = use.Codes };
            var expected = 0;
            for (var cid = 0; cid <= LastCid; cid++)
            {
                var glyph = map is null ? cid : map.ElementAtOrDefault(cid);
                var present = cid > 0 && (map is null || cid < map.Length) && glyph < count;
                var facts = PdfACidGlyphs.Facts(font, cid);
                var expectedFacts = new PdfAGlyphFacts(present ? null : ".notdef", cid == 0 || present, glyph < count ? glyph : 0, 0);
                if (PdfAFontCids.Contains(font, cid) != present || facts != expectedFacts)
                {
                    return false;
                }

                if (present)
                {
                    expected |= 0x80 >> cid;
                }
            }

            return PdfAFontCids.ListsAll(font, [bitmap]) == ((bitmap & 0x7F) == expected);
        });

    /// <summary>A CID-keyed CFF contributes its charset to the bitmap; name-keyed CFF has no CIDSet entries.</summary>
    /// <param name="keyed">Whether the generated compact font has a CID charset.</param>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public void CompactFontsUseTheirCharset(bool keyed)
    {
        var sfnt = TestCffFont.Create(new TestCffOptions { CidKeyed = keyed });
        _ = SfntFont.TryRead(sfnt, 0, out var face, out _);
        _ = CffProgram.TryParse(face!.Table(SfntTags.Cff).ToArray(), out var compact);
        Gen.Byte.Sample(code =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var use = new PdfAFontUse(document.Catalog, PdfAFontKind.Type0, PdfACidCodes.IdentityCodes);
            var font = new PdfAGlyphFont(use, new(true, true) { Cff = compact }, document.Objects) { Codes = use.Codes };
            var facts = PdfACidGlyphs.Facts(font, code);
            var glyph = compact!.GetGlyphByCid(code);
            var expected = keyed ? glyph > 0 : code < compact.GlyphCount;
            return PdfAFontCids.Contains(font, code) == (keyed && glyph > 0)
                && facts.Present == (code == 0 || expected) && PdfAFontCids.ListsAll(font, []) == !keyed;
        });
    }

    /// <summary>Unusable programs and missing code maps leave glyph facts unknown rather than inventing widths.</summary>
    [Test]
    public void UnavailableFactsStayUnknown() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (code, embedded, hasCodes) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var use = new PdfAFontUse(document.Catalog, PdfAFontKind.Type0, hasCodes ? PdfACidCodes.IdentityCodes : null);
            var font = new PdfAGlyphFont(use, new(embedded, embedded), document.Objects) { Codes = use.Codes, CidWidths = new(new PdfDictionary(null)) };
            var facts = PdfACidGlyphs.Facts(font, code);
            return !PdfAFontCids.Contains(font, code) && PdfAFontCids.ListsAll(font, []) && (!embedded || !hasCodes
                ? facts == default
                : facts == new PdfAGlyphFacts(".notdef", code == 0, TextUnits, TextUnits));
        });
}
