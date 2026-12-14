// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks a CID-keyed compact font with and without a mapping for the shown code.</summary>
public sealed class PdfACidGlyphsFuzzTests
{
    /// <summary>A name-keyed CFF uses its own encoding for an unmapped character and uses a nonzero CID directly otherwise.</summary>
    [Test]
    public void NameKeyedFontsChooseTheEncodingOnlyForCidZero() =>
        Gen.OneOf((int)'A', (int)'B', int.MaxValue, 1).Sample(static code =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            if (!CffProgram.TryParse(TestFontPrograms.Cff(), out var cff))
            {
                return false;
            }

            foreach (var mapped in new[] { true, false })
            {
                var codes = mapped ? PdfACidCodes.IdentityCodes : PdfACidCodes.FromContent(new());
                var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type0, codes), new(true, true) { Cff = cff }, doc.Objects) { Codes = codes };
                var glyph = mapped ? code : cff.GetGlyphByCharCode(code);
                var present = glyph >= 0 && glyph < cff.GlyphCount;
                var facts = PdfACidGlyphs.Facts(font, code);
                if (facts.Present != present || !facts.ProgramWidth.Equals(PdfAType1Glyphs.CffWidth(cff, present ? glyph : 0)))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A glyph in the charset is usable only when the CMap also maps the code.</summary>
    [Test]
    public void CidKeyedPresenceRequiresBothTables() =>
        Gen.Select(Gen.Bool, Gen.OneOf(TestFontPrograms.CidA, TestFontPrograms.CidB, int.MaxValue)).Sample(static (mapped, code) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var parsed = CffProgram.TryParse(TestFontPrograms.CidCff(), out var cff);
            var codes = mapped ? PdfACidCodes.IdentityCodes : PdfACidCodes.FromContent(new());
            var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type0, codes), new(true, parsed) { Cff = cff }, doc.Objects) { Codes = codes };
            var facts = PdfACidGlyphs.Facts(font, code);
            return parsed && facts.Present == (mapped && code != int.MaxValue);
        });
}
