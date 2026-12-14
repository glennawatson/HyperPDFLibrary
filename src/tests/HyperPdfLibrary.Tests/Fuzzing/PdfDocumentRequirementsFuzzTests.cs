// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Requirements;
using HyperPdfLibrary.Tests.Requirements;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks requirement dictionaries and the decisions they produce with different viewer capabilities.</summary>
public sealed class PdfDocumentRequirementsFuzzTests
{
    /// <summary>The number of independent small documents to read for each property.</summary>
    private const int DocumentSamples = 32;

    /// <summary>The largest number of repeated requests in a generated assessment.</summary>
    private const int MaximumRequests = 12;

    /// <summary>Only an unmet requirement contributes its clamped penalty, for both synchronous and asynchronous reads.</summary>
    /// <param name="support">The support offered by the viewer.</param>
    /// <returns>The sample run.</returns>
    [Test]
    [Arguments(PdfRequirementSupport.Supported)]
    [Arguments(PdfRequirementSupport.Partial)]
    [Arguments(PdfRequirementSupport.Unsupported)]
    public Task PenaltiesReflectViewerSupport(PdfRequirementSupport support) =>
        Gen.Select(Gen.Int, Gen.Int[1, MaximumRequests]).SampleAsync(
            async (penalty, count) =>
            {
                var entry = string.Create(CultureInfo.InvariantCulture, $"<< /S /Navigation /Penalty {penalty} >>");
                using var document = RequirementDocuments.Open($"[{string.Join(' ', Enumerable.Repeat(entry, count))}]");
                using var budget = FuzzInputs.Budget();
                var viewer = new PdfViewerCapability("Navigation", "Links", support, "2.0", "Viewer setting");
                var capabilities = new PdfRequirementCapabilities([viewer]);
                var list = await PdfDocumentRequirements.GetRequirementsAsync(document, budget.Token);
                var result = await PdfDocumentRequirements.EvaluateAsync(document, capabilities, budget.Token);
                var expected = support == PdfRequirementSupport.Supported ? 0 : Math.Clamp(penalty, 0, RequirementDocuments.Critical) * count;

                await Assert.That(result.TotalPenalty).IsEqualTo(expected);
                await Assert.That(PdfDocumentRequirements.Evaluate(document, capabilities).TotalPenalty).IsEqualTo(expected);
                await Assert.That(PdfDocumentRequirements.Evaluate(list, capabilities).TotalPenalty).IsEqualTo(expected);
                await Assert.That(result.Results.Count).IsEqualTo(count);
                await Assert.That(result.AllowsProcessing).IsEqualTo(expected < RequirementDocuments.Critical);
                await Assert.That(result.ExceedsDisplayLimit).IsEqualTo(expected > RequirementDocuments.Critical);
                await Assert.That(result.Results.All(row => row.IsMet == (support == PdfRequirementSupport.Supported))).IsTrue();
                await Assert.That(result.Results[0].Feature).IsEqualTo(viewer.Title);
                await Assert.That(result.Results[0].Message).Contains(viewer.Title);
                await Assert.That(result.Results[0].HandlersDisabled).IsTrue();
                await Assert.That(result.Results[0].Requirement).IsSameReferenceAs(list.Requirements[0]);
                await Assert.That(list.IsEmpty).IsFalse();
                await Assert.That(PdfDocumentRequirements.Evaluate(document).Decision).IsEqualTo(PdfRequirementDecision.Satisfied);
            },
            iter: DocumentSamples);

    /// <summary>A vendor requirement stays unknown regardless of the declared version or alternative handler.</summary>
    [Test]
    public void VendorRequirementsPreserveTheirData() =>
        Gen.Select(Gen.UInt, Gen.OneOf("JS", "NoOp", "Custom"), Gen.OneOf("/1.7", "/1", "/1..0", "/1.a", "/1234567890.1", "null", "false", "<< /Vendor 1 >>", "<< >>"))
            .Sample(
                static (id, handler, version) =>
                {
                    var type = string.Create(CultureInfo.InvariantCulture, $"Vendor{id}");
                    using var document = RequirementDocuments.Open($"[null <<>> << /S /{type} /V {version} /RH [null << /S /{handler} /Script (Check) >>] >>]");
                    var list = PdfDocumentRequirements.GetRequirements(document);
                    var result = PdfDocumentRequirements.Evaluate(document).Results.Single();
                    var alternative = result.Requirement.Handlers.Single();
                    const int malformedEntries = 2;
                    return list.SkippedEntries == malformedEntries && !list.WasTruncated && result.Outcome == PdfRequirementOutcome.UnknownType
                        && result.Message.Contains(type, StringComparison.Ordinal) && !result.HandlersDisabled
                        && alternative.Type == handler && alternative.IsRecognized == (handler != "Custom")
                        && alternative.ScriptName == (handler == "JS" ? "Check" : null);
                },
                iter: DocumentSamples);

    /// <summary>Only recognized security handlers with a supported algorithm version satisfy an encryption requirement.</summary>
    [Test]
    public void EncryptionRequirementsMatchTheDeclaredAlgorithm() =>
        Gen.Select(Gen.OneOf("Standard", "Adobe.PubSec", "Vendor"), Gen.Int[-1, MaximumRequests], Gen.Int)
            .Sample(
                static (filter, version, revision) =>
                {
                    var settings = string.Create(CultureInfo.InvariantCulture, $"<< /Filter /{filter} /V {version} /R {revision} >>");
                    using var document = RequirementDocuments.Open($"[<< /S /Encryption /Encrypt {settings} >> << /S /Encryption >>]");
                    var results = PdfDocumentRequirements.Evaluate(document).Results;
                    const int highestAlgorithm = 5;
                    return results[0].IsMet == (filter != "Vendor" && version is >= 1 and <= highestAlgorithm)
                        && results[0].Requirement.Encryption == new PdfRequirementEncryption(filter, version, revision)
                        && !results[1].IsMet;
                },
                iter: DocumentSamples);
}
