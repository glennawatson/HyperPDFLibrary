// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the mapping of individual PDF/A font failures to unique PDF/UA requirements.</summary>
public sealed class PdfUaFontChecksFuzzTests
{
    /// <summary>Either a missing glyph or a wrong width produces one finding, regardless of how many rules failed.</summary>
    [Test]
    public void RelatedRuleFailuresShareOneRequirement() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (glyph, width, mapping, value) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(document, PdfALevel.PdfA2A, budget.Token);
            context.Require(!glyph, PdfARule.GlyphPresent, null);
            context.Require(!width, PdfARule.GlyphWidth, null);
            context.Require(!mapping, PdfARule.GlyphToUnicode, null);
            context.Require(!value, PdfARule.GlyphToUnicodeValues, null);
            List<PdfUaFinding> findings = [];
            PdfUaFontChecks.AddFindings(context, findings);
            return findings.Count(static row => row.Requirement == PdfUaRequirement.FontGlyphs) == (glyph || width ? 1 : 0)
                && findings.Count(static row => row.Requirement == PdfUaRequirement.UnicodeMapping) == (mapping || value ? 1 : 0)
                && findings.TrueForAll(static row => row.PageIndex == PdfUaFinding.DocumentLevel);
        });
}
