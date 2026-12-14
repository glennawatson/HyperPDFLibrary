// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares preflight findings before and after a page is given structure tab order.</summary>
public sealed class PdfUaPreflightFuzzTests
{
    /// <summary>The number of page layouts to check.</summary>
    private const int Samples = 32;

    /// <summary>Only pages with annotations and no structure tab order need a tab-order repair.</summary>
    [Test]
    public void OnlyAnnotatedPagesNeedStructureOrder() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            PdfAccessibilityReportFuzzTests.Documents,
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (source, annotated, edited) =>
            {
                var spec = source with
                {
                    Layout = (builder, parent) =>
                    {
                        if (annotated)
                        {
                            _ = AccessibilityPdfs.AddAnnotation(builder, "/Subtype /Text /Contents (Summary)");
                        }

                        return AccessibilityPdfs.DefaultLayout(builder, parent);
                    },
                };
                using var document = TaggedTestDocument.Open(AccessibilityPdfs.Build(spec));
                using var budget = FuzzInputs.Budget();
                var findings = PdfUaPreflight.Check(document.Objects, edited, budget.Token);
                var report = new List<PdfUaFinding>();
                PdfUaReportChecks.Check(document, report, budget.Token);
                var page = PdfDocumentPages.GetPage(document, 0);
                var needed = page.Dictionary.GetArray(Objects.KnownName.Annots) is { Count: > 0 } && spec.PageExtra != "/Tabs /S";
                return findings.Contains(new(PdfUaRequirement.TabOrder, 0)) == needed && report.All(findings.Contains)
                    && findings.SequenceEqual(PdfUaPreflight.Check(document.Objects, edited, PdfUaClaim.Part1, budget.Token));
            },
            iter: Samples);
}
