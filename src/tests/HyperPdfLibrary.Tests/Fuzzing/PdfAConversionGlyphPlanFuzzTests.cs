// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how a substitute uses the original widths of the codes that were actually shown.</summary>
public sealed class PdfAConversionGlyphPlanFuzzTests
{
    /// <summary>Only mapped, permitted Unicode values enter the ToUnicode table. An unmapped custom glyph name does not produce replacement text.</summary>
    [Test]
    public void SubstituteTextRequiresAMappedGlyphName() =>
        Gen.Select(Gen.Byte, Gen.OneOf("A", "uni0000", "uniFEFF", "uniFFFE", "glyphWithoutMapping")).Sample(static (code, name) =>
        {
            var plan = new PdfAConversionGlyphPlan();
            PdfAConversionGlyphPlan.AddText(plan, code, System.Text.Encoding.ASCII.GetBytes(name));
            return name == "A" ? plan.Texts[code] == name : plan.Texts.Count == 0;
        });

    /// <summary>A width mismatch matters only for a shown code or an unknown usage inside the declared range. Missing metrics can use the program advance.</summary>
    [Test]
    public void OnlyShownMismatchesPreventSubstitution() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (declared, unknown, shown, knownMetrics) =>
        {
            using var doc = StructureDocuments.Open($"/Subtype /Type1 /BaseFont /Helvetica {(declared ? "/FirstChar 65 /Widths [0]" : string.Empty)}");
            var bytes = BundledFaces.Program(PdfFontResources.For(doc.Catalog), BundledFamily.Sans, false, false)!;
            if (!TrueTypeProgram.TryParse(bytes, out var program))
            {
                return false;
            }

            var plan = PdfAConversionGlyphPlan.Build(doc.Catalog, knownMetrics ? StandardFont.Helvetica : StandardFont.None, program, shown ? ['A'] : null, unknown);
            return plan.Glyphs.ContainsKey('A') != declared && plan.Widths.ContainsKey('A') != declared
                && (plan.Problem is not null) == (unknown || (shown && declared)) && (declared || plan.Texts['A'] == "A");
        });
}
