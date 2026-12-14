// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which Well-Tagged PDF findings apply to reuse and to accessibility on generated structure elements.</summary>
public sealed class PdfWtpdfReportFuzzTests
{
    /// <summary>The number of tagged documents to check.</summary>
    private const int Samples = 64;

    /// <summary>Every reuse finding also applies to the accessibility profile; accessibility-only findings do not count against reuse.</summary>
    [Test]
    public void ProfilesPartitionFindings() =>
        Gen.Select(
            PdfAccessibilityReportFuzzTests.Documents,
            Gen.OneOf("Document", "Figure", "Formula", "P", "L", "LI", "TH", "TD", "Link", "Annot", "H", "H7", "Note", "FENote", "Form", "Reference", "Custom"),
            Gen.OneOf(string.Empty, "/Alt (Text)", "/ID (a)", "/Lang (en)", "/A << /O /Table /Scope /Row >>")).Sample(
            static (source, type, attributes) =>
            {
                var spec = source with { Layout = (pdf, parent) => AccessibilityPdfs.Kids(pdf.Element(type, parent, $"/K 0 {attributes}")) };
                using var document = TaggedTestDocument.Open(AccessibilityPdfs.Build(spec));
                using var budget = FuzzInputs.Budget();
                var report = PdfDocumentWtpdf.Check(document, budget.Token);
                return report.CountFor(PdfWtpdfProfile.None) == 0 && report.CountFor(PdfWtpdfProfile.Accessibility) == report.Findings.Length
                    && report.CountFor(PdfWtpdfProfile.Reuse) == Array.FindAll(report.Findings, static item => item.Profile == PdfWtpdfProfile.Reuse).Length
                    && Array.TrueForAll(report.Findings, static item => item.Clause.Length > 0 && item.Message.Length > 0 && item.ElementNumber >= 0)
                    && !report.DeclaresReuse && !report.DeclaresAccessibility;
            },
            iter: Samples);
}
