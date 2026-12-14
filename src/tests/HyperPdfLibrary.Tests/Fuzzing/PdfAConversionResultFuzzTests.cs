// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the relationship between a rule result, a validation report and a conversion result.</summary>
public sealed class PdfAConversionResultFuzzTests
{
    /// <summary>A failed rule retains its evidence when reported by conversion and claim checking.</summary>
    [Test]
    public void FindingsAndConversionNotesRetainTheirEvidence() =>
        Gen.Select(Gen.Enum<PdfALevel>(), Gen.Byte, Gen.Bool).Sample(static (level, count, removed) =>
        {
            var rule = new PdfARuleResult(PdfALevels.Specification(level), "6.1", "1", "Check the trailer", count, "trailer");
            var note = new PdfAConversionNote(rule.Specification, rule.Clause, rule.Description);
            PdfARuleResult[] broken = rule.Passed ? [] : [rule];
            var report = new PdfAValidationReport(level, broken, [rule], []);
            var check = new PdfAClaimCheck(level, removed, broken);
            var result = new PdfAConversionResult(level, [], rule.Passed ? [] : [note], report);
            return result.Converted == report.Passed && result.Converted == (count == 0) && check.Removed == removed && check.Broken.Length == broken.Length
                && rule.Failures == count && rule.Test == "1" && rule.Context == "trailer" && note.Description == rule.Description && result.Report == report;
        });
}
