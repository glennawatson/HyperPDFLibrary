// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a standards report keeps the identity, human-review flag and status of each rule.</summary>
public sealed class PdfStandardsRuleReportFuzzTests
{
    /// <summary>A revised copy of a rule reports the new clause even if the old reference was read first.</summary>
    [Test]
    public void RuleReferencesFollowTheCurrentClause() =>
        Gen.Select(Gen.Enum<PdfStandardsRuleStatus>(), Gen.Enum<PdfStandardsProfile>(), Gen.Bool).Sample(static (status, profile, review) =>
        {
            var rule = new PdfStandardsRule("PDF", "6.1", "1", "A checked rule", review);
            var original = rule.Reference;
            var revised = rule with { Clause = "7.1" };
            var result = new PdfStandardsRuleResult(revised, status);
            var criterion = new PdfStandardsCriterionResult("1.3.1", [result]);
            var report = new PdfStandardsRuleReport(profile, criterion.Results);
            return original == "6.1:1" && revised.Reference == "7.1:1" && revised.Specification == rule.Specification && revised.Description == rule.Description
                && revised.Clause != rule.Clause && revised.TestNumber == rule.TestNumber && revised.NeedsHumanReview == review && report.Profile == profile
                && report.GetResults(status) is [var found] && found == result && report.Count(status) == 1;
        });
}
