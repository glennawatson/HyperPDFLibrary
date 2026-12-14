// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Requirements;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that requirement assessments keep the viewer's decision separate from what the document requested.</summary>
public sealed class PdfRequirementAssessmentFuzzTests
{
    /// <summary>The penalty belongs to the request, but applies only when the feature was not met.</summary>
    [Test]
    public void AssessmentsRetainFeatureDetailsAndOnlyApplyUnmetPenalties() =>
        Gen.Select(Gen.Enum<PdfRequirementOutcome>(), Gen.Enum<PdfRequirementSupport>(), Gen.Byte).Sample(static (outcome, support, penalty) =>
        {
            const string type = "Encryption";
            var capability = new PdfViewerCapability(type, "Encryption support", support, "2.0", "Viewer policy");
            var caps = new PdfRequirementCapabilities([capability]);
            var encryption = new PdfRequirementEncryption("Standard", penalty, 1);
            var version = new PdfRequirementVersion(capability.SupportedVersion, false, true);
            var handler = new PdfRequirementHandler(type, null, true);
            var request = new PdfRequirement(type, version, penalty, [handler], encryption);
            var list = new PdfRequirementList([request], 0, false);
            var change = new PdfRequirementChange(request.Type, capability.Note);
            var result = new PdfRequirementResult(request, outcome, change.Type, change.Message, true);
            var assessment = new PdfRequirementAssessment([result], result.AppliedPenalty, PdfRequirementDecision.Satisfied, result.Message);
            return caps.Entries[0].Support == support && list.Requirements[0].Penalty == penalty && PdfRequirementList.Empty.Requirements.Count == 0
                && encryption.Filter == "Standard" && encryption.Version == penalty && encryption.Revision == 1 && assessment.Summary == capability.Note
                && assessment.TotalPenalty == (outcome == PdfRequirementOutcome.Met ? 0 : penalty) && assessment.Results[0].Requirement == request;
        });
}
