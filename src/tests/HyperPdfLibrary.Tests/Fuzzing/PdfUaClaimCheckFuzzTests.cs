// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Tagged;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the claim left in a saved document against the writer's report of its repairs.</summary>
public sealed class PdfUaClaimCheckFuzzTests
{
    /// <summary>The number of different combinations of catalog flags and structure trees.</summary>
    private const int DocumentSamples = 32;

    /// <summary>Repairs retain the location and requirement of the original problem.</summary>
    [Test]
    public void RepairListsKeepTheOriginalPage() =>
        Gen.Select(Gen.Enum<PdfUaRequirement>(), Gen.Bool, Gen.Byte).Sample(static (requirement, repaired, page) =>
        {
            var problem = new PdfUaProblem(requirement, "7.1", "A page issue", page, repaired);
            var check = new PdfUaClaimCheck([problem]);
            var expected = repaired ? check.GetRepaired() : check.GetUnrepaired();
            return !check.Passed && expected is [var actual] && actual.Requirement == requirement && actual.PageIndex == page && actual.Repaired == repaired;
        });

    /// <summary>A saved file keeps its claim only when no unrepaired problem remains.</summary>
    /// <returns>The generated saves.</returns>
    [Test]
    public Task UnrepairedClaimsAreRemoved() =>
        PdfAccessibilityReportFuzzTests.Documents.SampleAsync(
            static async spec =>
            {
                using var document = TaggedTestDocument.Open(AccessibilityPdfs.Build(spec));
                using var budget = FuzzInputs.Budget();
                PdfDocumentMetadataEditing.SetMetadata(document, new() { Title = "Accessible reading" });
                var report = new PdfSaveReport { UnmetUaClaim = PdfUaUnmetClaimAction.RemoveClaim };
                await using var destination = new MemoryStream();
                await PdfCompactWriter.SaveAsync(document.Objects, PdfCompactOptions.Default, destination, report, budget.Token);
                using var reopened = TaggedTestDocument.Open(destination.ToArray());
                var accessibility = await PdfDocumentAccessibility.GetAccessibilityReportAsync(reopened, budget.Token);
                var check = report.UaClaim!;
                var repaired = check.GetRepaired();
                var unrepaired = check.GetUnrepaired();
                await Assert.That(check.Removed).IsEqualTo(!accessibility.Claim.IsClaimed);
                await Assert.That(check.Removed).IsEqualTo(unrepaired.Length != 0);
                await Assert.That(check.Passed).IsEqualTo(check.Problems.Count == 0);
                await Assert.That(repaired.Length + unrepaired.Length).IsEqualTo(check.Problems.Count);
                await Assert.That(Array.TrueForAll(repaired, static item => item.Repaired)).IsTrue();
                await Assert.That(Array.TrueForAll(unrepaired, static item => !item.Repaired && item.Clause.Length > 0 && item.Message.Length > 0)).IsTrue();
            },
            iter: DocumentSamples);
}
