// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that PDF/A rule reports agree across validation entry points for generated page streams.</summary>
public sealed class PdfAValidatorFuzzTests
{
    /// <summary>The number of generated documents to check at different levels.</summary>
    private const int ValidationSamples = 50;

    /// <summary>Checking an absent or unrecognized claim does not select a level on the caller's behalf.</summary>
    [Test]
    public void UnclaimedDocumentsDoNotHaveAnImplicitReport() =>
        Gen.Bool.Sample(static invalid =>
        {
            var pdf = ConformancePdf.Page();
            if (invalid)
            {
                ConformancePdf.Claim(pdf, 0, "Z", null);
            }

            using var doc = PdfDocumentReader.Open(pdf.ToBytes(), null);
            return PdfAValidator.Validate(doc) is null;
        });

    /// <summary>Page operators and resources may change findings but not which checked rules the report identifies as failed.</summary>
    /// <returns>The generated checks.</returns>
    [Test]
    public Task FailedRulesMatchTheCheckedResults() =>
        Gen.Select(
            FuzzInputs.SyntaxSoup,
            Gen.Enum<PdfALevel>(),
            Gen.OneOf(string.Empty, "/Font << /F1 << /Subtype /Type1 /BaseFont /Helvetica >> >>", "/ExtGState << /GS1 << /CA 0.4 >> >>")).SampleAsync(
            static async (content, level, resources) =>
            {
                using var budget = FuzzInputs.Budget();
                var pdf = PdfA1Cases.Page(resources, Encoding.Latin1.GetString(content));
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var report = await PdfAValidator.ValidateAsync(document, level, budget.Token);
                await Assert.That(report.Level).IsEqualTo(level);
                await Assert.That(report.Passed).IsEqualTo(Array.TrueForAll(report.Checked, static rule => rule.Passed));
                await Assert.That(report.Failed.SequenceEqual(report.Checked.Where(static rule => !rule.Passed))).IsTrue();
                await Assert.That(report.Unchecked.Intersect(report.Checked)).IsEmpty();
            },
            iter: ValidationSamples);

    /// <summary>Switching explicit levels does not change the claim or the result of checking that claim.</summary>
    [Test]
    public void ExplicitLevelDoesNotReplaceTheClaim() =>
        Gen.Select(Gen.OneOf(PdfA1Cases.All()), Gen.Enum<PdfALevel>()).Sample(
            static (item, level) =>
            {
                using var document = PdfDocumentReader.Open(item.File, null);
                var explicitReport = PdfAValidator.Validate(document, level);
                var claimed = PdfAValidator.Validate(document)!;
                return explicitReport.Level == level && PdfAValidator.ClaimedLevel(document) == PdfALevel.PdfA1B
                    && claimed.Level == PdfALevel.PdfA1B && PdfARuleResults.Checked(claimed, item.Rule)
                    && PdfARuleResults.Failed(claimed, item.Rule) == item.Fails;
            },
            iter: ValidationSamples);
}
