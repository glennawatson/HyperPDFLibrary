// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the text position and character map of each writing direction across spaced and plain shows.</summary>
public sealed class PageContentParseTextFuzzTests
{
    /// <summary>Samples of a generated CID font.</summary>
    private const int Samples = 16;

    /// <summary>Without a selected font there is no way to decode character codes or advance the text position.</summary>
    [Test]
    public void MissingFontLeavesTheShowEmpty() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var state = new PageContentParseScratch().Parser;
            PageContentParseText.ShowBytes(state, bytes);
            return state.Text.Length == 0 && state.Glyphs.Count == 0 && state.CodeBytes.Count == 0 && state.ShowAdvance is 0
                && PageContentParseText.UnionBoxes([.. state.Glyphs]) == default;
        });

    /// <summary>Spaced shows preserve the two-byte codes, use the glyph advance on the writing axis and apply the quote operands.</summary>
    [Test]
    public void CidShowRetainsItsCodesAndAxis() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (vertical, extra) =>
            {
                const string mapping = "begincmap 1 begincodespacerange <0000> <FFFF> endcodespacerange 1 beginbfchar <0022> <0041> endbfchar endcmap";
                var count = PageContentParseText.StackStringBytes + extra;
                var codes = string.Concat(Enumerable.Repeat("0022", count));
                using var fixture = new FontTestDocument(new()
                {
                    Subtype = "Type0",
                    CidEncoding = vertical ? "/Identity-V" : "/Identity-H",
                    Program = TestFont.Create(),
                    ToUnicode = mapping,
                    Content = string.Create(CultureInfo.InvariantCulture, $"BT /F1 1 Tf 1 TL [<0022> 1000 <0022> /skip] TJ {extra} 1 <{codes}> \" ET"),
                });
                var objects = PdfPageContentReader.Read(fixture.Document, 0).Objects;
                var pair = (PdfTextObject)objects[0];
                var line = (PdfTextObject)objects[1];
                if (pair.Text != "AA" || line.Text != new string('A', count) || line.GlyphCount != count || !pair.GetCodeBytes(0).SequenceEqual("\0\""u8))
                {
                    return false;
                }

                var position = pair.PositionAfter;
                return pair.IsVertical == vertical && line.SpacingOperandWord - extra is 0 && line.SpacingOperandCharacter is 1
                    && (vertical ? position.X is 0 && position.Y < 0 : position.Y is 0)
                    && pair.Glyphs[1].Kerning - PdfPageContentTextWriter.Thousandths is 0;
            },
            iter: Samples);
}
