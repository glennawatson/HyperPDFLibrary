// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Requirements;
using HyperPdfLibrary.Tests.Requirements;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks requirement descriptions and the notices produced when an edit removes a requirement.</summary>
public sealed class PdfRequirementTextFuzzTests
{
    /// <summary>The number of edited documents to write.</summary>
    private const int SaveSamples = 16;

    /// <summary>A description of an unmet version names the capability and its penalty even without a version string.</summary>
    [Test]
    public void DescriptionsIdentifyTheFeature() =>
        Gen.Select(Gen.String, Gen.Int[0, RequirementDocuments.Critical], Gen.Enum<PdfRequirementOutcome>()).Sample(static (title, penalty, outcome) =>
        {
            var capability = new PdfViewerCapability("Navigation", title, PdfRequirementSupport.Supported, "2.0", string.Empty);
            var requirement = new PdfRequirement(capability.Type, null, penalty, [], null);
            var description = PdfRequirementText.Describe(requirement, capability, outcome);
            return description.StartsWith(title, StringComparison.Ordinal)
                && (outcome == PdfRequirementOutcome.Met || description.Contains(penalty.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        });

    /// <summary>Removing a stale requirement reports its type and feature name, without also dropping a navigation requirement.</summary>
    [Test]
    public void RemovedFeaturesAreNamedInTheSaveReport() =>
        Gen.OneOf("Collection", "CollectionEditing", "Attachment", "AttachmentEditing", "DigSig").Sample(
            static type =>
            {
                using var document = RequirementDocuments.Open($"[<< /S /{type} >> << /S /Navigation >>]");
                PdfDocumentMetadataEditing.SetMetadata(document, RequirementDocuments.TitleEdit);
                var report = new PdfSaveReport();
                var retained = RequirementDocuments.SaveIncremental(document, report);
                var removed = report.Requirements.Single();
                var feature = PdfRequirementCapabilities.Default.Find(type)!;
                return retained is ["Navigation"] && removed.Type == type && removed.Message.Contains(feature.Title, StringComparison.Ordinal);
            },
            iter: SaveSamples);
}
