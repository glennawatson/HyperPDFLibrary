// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks report totals and profile decisions against the evidence in generated tagged documents.</summary>
public sealed class PdfAccessibilityReportFuzzTests
{
    /// <summary>The number of tagged documents to check per property.</summary>
    private const int DocumentSamples = 64;

    /// <summary>Gets tagged files with independent structure, metadata, language and page settings.</summary>
    internal static Gen<AccessibilitySpec> Documents { get; } =
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf("/Lang (en-GB)", "/Lang (bad tag!)", string.Empty), Gen.OneOf("/Tabs /S", "/Tabs /R", string.Empty))
            .Select(static (tree, marked, title, lang, tabs) => new AccessibilitySpec
            {
                Tree = tree,
                MarkInfo = marked ? "/MarkInfo << /Marked true >>" : "/MarkInfo << /Marked false >>",
                Xmp = AccessibilityPdfs.Packet(1, title),
                Lang = lang,
                PageExtra = tabs,
            });

    /// <summary>A page summary, document flags and criterion mapping retain the independent evidence the caller supplied.</summary>
    [Test]
    public void ConstructedSummaryExposesItsCatalogAndPageEvidence() =>
        Gen.Select(Gen.Enum<PdfAccessibilityCode>(), Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (code, count, title, display, tabs) =>
        {
            var page = new PdfAccessibilityPage(count, count, tabs, 0, 0, 0);
            var report = new PdfAccessibilityReport(default, true, true, "en", title, display, !tabs, [page], [], [new(code, count)]);
            var criteria = PdfAccessibilityWcag.GetSuccessCriteria(code);
            var advice = new PdfTagAdvice("7.1", "Describe the element.", count);
            var wtpdf = new PdfWtpdfReport(true, false, [new(PdfWtpdfProfile.Reuse, advice.Clause, advice.Message, advice.ElementNumber)]);
            return report.Language == "en" && report.HasTitle == title && report.DisplayDocTitle == display && report.HasSuspects != tabs && report.GetCount(code) == count
                && report.Pages[0].PageIndex == count && report.Pages[0].AnnotationCount == count && report.Pages[0].TabsFollowStructure == tabs
                && Array.TrueForAll(criteria, static criterion => criterion.Length > 0) && wtpdf.CountFor(PdfWtpdfProfile.Reuse) == 1 && wtpdf.Findings[0].Message == advice.Message;
        });

    /// <summary>The document flags reflect the catalog and per-code totals account for every reported finding.</summary>
    [Test]
    public void FlagsAndCountsReflectTheFile() =>
        Documents.Sample(
            static spec =>
            {
                using var document = TaggedTestDocument.Open(AccessibilityPdfs.Build(spec));
                using var budget = FuzzInputs.Budget();
                var report = PdfDocumentAccessibility.GetAccessibilityReport(document, budget.Token);
                return report.HasStructureTree == spec.Tree && report.IsMarked == spec.MarkInfo.Contains("true", StringComparison.Ordinal)
                    && report.TotalCount == report.Counts.Sum(static count => count.Count)
                    && report.Findings.All(finding => report.GetCount(finding.Code) > 0 && finding.Message.Length > 0)
                    && report.Counts.All(count => report.GetCount(count.Code) == count.Count)
                    && report.GetCount((PdfAccessibilityCode)(-1)) == 0;
            },
            iter: DocumentSamples);

    /// <summary>Each rule has exactly one status, and grouping by status preserves the order in the profile.</summary>
    [Test]
    public void StatusGroupsPartitionEachProfile() =>
        Gen.Select(Documents, Gen.Enum<PdfStandardsProfile>()).Sample(
            static (spec, profile) =>
            {
                using var document = TaggedTestDocument.Open(AccessibilityPdfs.Build(spec));
                using var budget = FuzzInputs.Budget();
                var report = PdfDocumentStandards.Check(document, profile, budget.Token);
                var rules = PdfDocumentStandards.GetRules(profile);
                return report.Profile == profile && report.Results.Select(static result => result.Rule).SequenceEqual(rules)
                    && Enum.GetValues<PdfStandardsRuleStatus>().All(status => report.Count(status) == report.GetResults(status).Length
                        && report.GetResults(status).SequenceEqual(report.Results.Where(result => result.Status == status)))
                    && report.GetBySuccessCriterion().All(static criterion => criterion.Criterion.Length > 0 && criterion.Results.Length > 0);
            },
            iter: DocumentSamples);
}
