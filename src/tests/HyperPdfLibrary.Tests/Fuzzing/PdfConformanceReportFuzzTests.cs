// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the reading report against the independent declarations and features written to a PDF.</summary>
public sealed class PdfConformanceReportFuzzTests
{
    /// <summary>A three-component device space.</summary>
    private const int Rgb = 3;

    /// <summary>A reported claim and output intent retain the exact declarations, independently of the restrictions a feature broke.</summary>
    [Test]
    public void DeclaredIntentAndConflictsRemainIndependent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Enum<PdfConformanceFinding>(), Gen.Byte).Sample(static (profile, conflict, feature, revision) =>
        {
            var claim = new PdfAClaim(PdfAClaim.Part2, "B", revision);
            var intent = new PdfOutputIntentSummary("GTS_PDFA1", "condition", "registry", "printer", profile, profile ? Rgb : 0, profile ? "RGB" : null);
            var observation = new PdfConformanceObservation(feature, 1, intent.Info, conflict);
            var report = new PdfConformanceReport(true, claim, null, null, [intent], [observation]);
            var saved = report.OutputIntents[0];
            return report.PdfA?.Conformance == "B" && report.PdfA.Revision == revision && report.HasConflicts == conflict && report.TryGet(feature, out var seen) && seen == observation
                && saved.Subtype == "GTS_PDFA1" && saved.OutputConditionIdentifier == "condition" && saved.RegistryName == "registry" && saved.Info == "printer"
                && saved.HasProfile == profile && saved.ProfileComponents == (profile ? Rgb : 0) && (saved.ProfileColorSpace == "RGB") == profile;
        });

    /// <summary>Profile components and claim restrictions are independent; LZW conflicts only with PDF/A parts one to three.</summary>
    [Test]
    public void OutputIntentAndObservationsReflectTheInput() =>
        Gen.Select(Gen.OneOf(0, 1, PdfAClaim.Part2, PdfAClaim.Part3, PdfAClaim.Part4), Gen.OneOf(0, 1, Rgb, ConformancePdf.CmykComponents), Gen.Bool, Gen.Bool)
            .Sample(static (part, components, lzw, script) =>
            {
                var pdf = ConformancePdf.Page();
                if (part != 0)
                {
                    ConformancePdf.Claim(pdf, part, part == PdfAClaim.Part4 ? null : "B", null);
                }

                ConformancePdf.Intent(pdf, ConformancePdf.PdfASubtype, [0], components);
                if (lzw)
                {
                    _ = pdf.AddStream("/Filter [/LZWDecode]", string.Empty);
                }

                if (script)
                {
                    pdf.CatalogEntries += " /OpenAction << /S /JavaScript /JS () >>";
                }

                using var doc = PdfDocumentReader.Open(pdf.ToBytes(), null);
                using var budget = FuzzInputs.Budget();
                var report = PdfDocumentConformance.GetConformance(doc, budget.Token);
                var space = components switch { 1 => "GRAY", Rgb => "RGB", ConformancePdf.CmykComponents => "CMYK", _ => null };
                var expectedIntent = new PdfOutputIntentSummary(ConformancePdf.PdfASubtype, "Test condition", "http://www.color.org", "Test info", true, components, space);
                return report.OutputIntents is [var intent] && intent == expectedIntent && report.HasXmp == (part != 0) && report.PdfA?.Part == (part == 0 ? null : part)
                    && report.PdfXVersion is null && report.PdfUaPart is null && (report.PdfAValidation is not null) == (part != 0)
                    && report.TryGet(PdfConformanceFinding.LzwFilter, out var filter) == lzw && (!lzw || filter.Count == 1)
                    && report.TryGet(PdfConformanceFinding.JavaScript, out _) == script
                    && report.HasConflicts == (part != 0 && (script || (lzw && part != PdfAClaim.Part4)))
                    && Array.TrueForAll(report.Observations, o => report.TryGet(o.Kind, out var found) && found == o);
            });
}
