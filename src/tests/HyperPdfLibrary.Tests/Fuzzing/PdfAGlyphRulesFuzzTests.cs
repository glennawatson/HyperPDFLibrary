// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which shown glyphs need replacement text for a private Unicode character.</summary>
public sealed class PdfAGlyphRulesFuzzTests
{
    /// <summary>A missing Type 3 procedure and a mismatched declared width are reported for rendered text, not invisible text.</summary>
    [Test]
    public void InvisibleGlyphsDoNotRequireRenderableOutlinesOrWidths() =>
        Gen.Bool.Sample(static visible =>
        {
            using var doc = StructureDocuments.Open("/FirstChar 65 /LastChar 65 /Widths [200] /Encoding << /Differences [65 /A] >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2U, budget.Token);
            var font = new PdfAFontUse(doc.Catalog, PdfAFontKind.Type3, null);
            font.Glyphs['A'] = visible ? PdfAGlyphUse.Rendered : PdfAGlyphUse.Invisible;
            PdfAGlyphRules.Check(context, font);
            return (context.FailureOf(PdfARule.GlyphPresent) is not null) == visible && (context.FailureOf(PdfARule.GlyphWidth) is not null) == visible;
        });

    /// <summary>A private code needs ActualText only when it is shown. An unused font must not produce a glyph finding.</summary>
    [Test]
    public void ActualTextCoversPrivateIdentityMappings() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (shown, privateUse, replaced, offset) =>
        {
            const int privateStart = 0xE000;
            using var doc = StructureDocuments.Open("/ToUnicode /Identity-H");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2U, budget.Token);
            var use = new PdfAFontUse(doc.Catalog, PdfAFontKind.Type0, PdfACidCodes.IdentityCodes);
            if (shown)
            {
                use.Glyphs[(privateUse ? privateStart : 0) + offset] = replaced ? PdfAGlyphUse.Rendered : PdfAGlyphUse.Rendered | PdfAGlyphUse.WithoutActualText;
            }

            PdfAGlyphRules.Check(context, use);
            return (context.FailureOf(PdfARule.GlyphPrivateUseActualText) is not null) == (shown && privateUse && !replaced);
        });
}
