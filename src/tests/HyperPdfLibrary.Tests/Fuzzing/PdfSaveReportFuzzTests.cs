// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.Requirements;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which save results and caller settings survive report reuse.</summary>
public sealed class PdfSaveReportFuzzTests
{
    /// <summary>Reset clears every outcome but not the caller's policy for unmet accessibility claims.</summary>
    [Test]
    public void ResetPreservesPolicyNotOutcomes() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Enum<PdfUaUnmetClaimAction>()).Sample(static (page, security, policy) =>
        {
            var report = new PdfSaveReport { Claim = new(default, false, []), UaClaim = new([]), PdfMacWritten = true, UnmetUaClaim = policy };
            var trap = new PdfTrapNetworkChange(page, PdfTrapNetworkAction.Repaired, default);
            var requirement = new PdfRequirementChange("Collection", $"Page {page}");
            report.SetTrapNetworks([trap]);
            report.SetRequirements([requirement]);
            var error = new PdfException(security ? PdfError.Security : PdfError.Format, "Save stopped.");
            PdfSaveReport.NoteFailure(null, error);
            PdfSaveReport.NoteFailure(report, error);
            var recorded = report.TrapNetworks.Single() == trap && report.Requirements.Single() == requirement && report.Failure == (security ? error.Message : null);
            report.Reset();
            return recorded && IsEmpty(report) && report.UnmetUaClaim == policy;
        });

    /// <summary>Checks all report outputs after reuse.</summary>
    /// <param name="report">The report.</param>
    /// <returns>Whether it has no outcomes to display.</returns>
    private static bool IsEmpty(PdfSaveReport report) =>
        report.Claim is null && report.UaClaim is null && !report.PdfMacWritten && report.Failure is null && report.TrapNetworks.Count == 0 && report.Requirements.Count == 0;
}
