// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks editing permissions against the archival and accessibility claims in catalog metadata.</summary>
public sealed class PdfEditConformanceFuzzTests
{
    /// <summary>Only parts three and four F allow arbitrary attachments. Every archival level restricts scripts.</summary>
    [Test]
    public void ArchivalEditsRespectTheClaimedLevel() =>
        Gen.Select(Gen.Int[-1, PdfAClaim.Part4], Gen.Bool).Sample(static (part, files) =>
        {
            var pdf = ConformancePdf.Page();
            if (part >= 0)
            {
                ConformancePdf.Claim(pdf, part, files ? " f " : "B", null);
            }

            using var doc = PdfDocumentReader.Open(pdf.ToBytes(), null);
            var attachments = part <= 0 || part == PdfAClaim.Part3 || (files && part == PdfAClaim.Part4);
            return Permitted(() => PdfEditConformance.RequireEmbeddedFilesAllowed(doc)) == attachments
                && Permitted(() => PdfEditConformance.RequireCollectionAllowed(doc)) == attachments
                && Permitted(() => PdfEditConformance.RequireLayersAllowed(doc)) == (part != 1)
                && Permitted(() => PdfEditConformance.RequireScriptsAllowed(doc, "scripts")) == (part <= 0)
                && PdfEditConformance.NeedsAssociatedFile(doc) == (part >= PdfAClaim.Part3)
                && PdfEditConformance.ClaimsPdfA(doc) == (part > 0);
        });

    /// <summary>Untagged annotations and file-name window titles are disallowed only for accessibility claims.</summary>
    [Test]
    public void AccessibilityEditsRespectTheClaimedLevel() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (metadata, accessibility) =>
        {
            var pdf = ConformancePdf.Page();
            if (metadata)
            {
                ConformancePdf.AttachXmp(pdf, "xmlns:ua='http://www.aiim.org/pdfua/ns/id/'", accessibility ? "<ua:part>1</ua:part>" : string.Empty);
            }

            using var doc = PdfDocumentReader.Open(pdf.ToBytes(), null);
            return Permitted(() => PdfEditConformance.RequireUntaggedAnnotationsAllowed(doc)) == !(metadata && accessibility)
                && Permitted(() => PdfEditConformance.RequireDocumentTitleShown(doc)) == !(metadata && accessibility);
        });

    /// <summary>Only a conformance refusal counts as a rejected edit.</summary>
    /// <param name="check">The edit guard.</param>
    /// <returns>Whether the edit is allowed.</returns>
    private static bool Permitted(Action check)
    {
        try
        {
            check();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
