// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares the synchronous and prefetched results for every rule in a generated standards profile.</summary>
public sealed class PdfDocumentStandardsFuzzTests
{
    /// <summary>The report keeps the profile's published rule order and gives the same status through either reader.</summary>
    /// <returns>The report comparisons.</returns>
    [Test]
    public Task ReportsMatchTheSelectedProfile() =>
        Gen.Select(Gen.Enum<PdfStandardsProfile>(), Gen.Bool).SampleAsync(static async (profile, tagged) =>
        {
            using var document = PdfDocumentReader.Open(tagged ? EditingTestDocuments.CreateStructured() : EditingTestDocuments.CreateFlat(1), null);
            using var budget = FuzzInputs.Budget();
            var rules = PdfDocumentStandards.GetRules(profile);
            var direct = Read(document, profile);
            var result = await PdfDocumentStandards.CheckAsync(document, profile, budget.Token);
            await Assert.That(result.Profile).IsEqualTo(profile);
            await Assert.That(result.Results.Select(static item => item.Rule).SequenceEqual(rules)).IsTrue();
            await Assert.That(result.Results.SequenceEqual(direct.Results)).IsTrue();
        });

    /// <summary>Runs the check through the synchronous entry point.</summary>
    /// <param name="document">The source.</param>
    /// <param name="profile">The rules to evaluate.</param>
    /// <returns>The ordered results.</returns>
    private static PdfStandardsRuleReport Read(PdfDocument document, PdfStandardsProfile profile) => PdfDocumentStandards.Check(document, profile);
}
