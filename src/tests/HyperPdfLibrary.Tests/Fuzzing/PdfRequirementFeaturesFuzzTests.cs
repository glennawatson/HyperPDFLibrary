// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Requirements;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the evidence that lets an edited file keep or drop a document requirement.</summary>
public sealed class PdfRequirementFeaturesFuzzTests
{
    /// <summary>The number of generated variants of each document shape.</summary>
    private const int Samples = 32;

    /// <summary>A vendor spelling one character away from a known feature is not grounds to remove it on save.</summary>
    /// <param name="known">A requirement whose absence can be proved.</param>
    [Test]
    [Arguments("Collection")]
    [Arguments("CollectionEditing")]
    [Arguments("Attachment")]
    [Arguments("AttachmentEditing")]
    [Arguments("DigSig")]
    [Arguments("DigSigValidation")]
    [Arguments("DigSigMDP")]
    public void NearMatchesAreNeverRemoved(string known) =>
        Gen.Char['0', '9'].Sample(
            replacement =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var store = document.Objects;
                var digit = replacement.ToString();
                for (var i = 0; i < known.Length; i++)
                {
                    var spelling = string.Concat(known.AsSpan(0, i), digit, known.AsSpan(i + 1));
                    if (PdfRequirementFeatures.IsAbsent(store, spelling))
                    {
                        return false;
                    }
                }

                return PdfRequirementFeatures.IsAbsent(store, known);
            },
            iter: Samples);

    /// <summary>A portfolio or embedded files name tree takes precedence over page annotations.</summary>
    /// <param name="catalog">The catalog entries.</param>
    /// <param name="collection">Whether a portfolio is present.</param>
    /// <param name="embedded">Whether these entries provide attachments.</param>
    [Test]
    [Arguments("", false, false)]
    [Arguments("/Collection << >>", true, true)]
    [Arguments("/Names << >>", false, false)]
    [Arguments("/Names << /EmbeddedFiles << /Names [(readme) << /Type /Filespec >>] >> >>", false, true)]
    public void AttachmentEvidenceSurvivesUnrelatedAnnotations(string catalog, bool collection, bool embedded) =>
        Gen.Select(Gen.Bool, Gen.OneOf(string.Empty, "null", "<< /Subtype /Text >>")).Sample(
            (addAttachment, unrelated) =>
            {
                var annotation = addAttachment ? "<< /Subtype /FileAttachment >>" : string.Empty;
                using var document = StructureDocuments.OpenPage(catalog, $"/Annots [{unrelated} {annotation}]");
                var store = document.Objects;
                return PdfRequirementFeatures.IsAbsent(store, "Collection") == !collection
                    && PdfRequirementFeatures.IsAbsent(store, "CollectionEditing") == !collection
                    && PdfRequirementFeatures.IsAbsent(store, "Attachment") == !(addAttachment || embedded)
                    && PdfRequirementFeatures.IsAbsent(store, "AttachmentEditing") == !(addAttachment || embedded);
            },
            iter: Samples);

    /// <summary>Only a populated signature supports validation, but an empty signature field still supports signing.</summary>
    /// <param name="catalog">The catalog's form.</param>
    /// <param name="field">The field, if the form refers to one.</param>
    /// <param name="canSign">Whether a signature field exists.</param>
    /// <param name="canValidate">Whether a signature value exists.</param>
    [Test]
    [Arguments("", "<< >>", false, false)]
    [Arguments("/AcroForm << >>", "<< >>", false, false)]
    [Arguments("/AcroForm << /Fields [null 4 0 R] >>", "<< /Kids [null << /FT /Tx >>] >>", false, false)]
    [Arguments("/AcroForm << /Fields [4 0 R] >>", "<< /Kids [<< /FT /Sig >>] >>", true, false)]
    [Arguments("/AcroForm << /Fields [4 0 R] >>", "<< /Kids [4 0 R] >>", false, false)]
    [Arguments("/AcroForm << /Fields [4 0 R] >>", "<< /FT /Sig /V 5 0 R >>", true, true)]
    public void SigningAndValidationNeedDifferentEvidence(string catalog, string field, bool canSign, bool canValidate) =>
        Gen.UInt.Sample(
            id =>
            {
                using var document = StructureDocuments.Open(catalog, field, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 0 0 0] /Contents <00> >>");
                var store = document.Objects;
                return PdfRequirementFeatures.IsAbsent(store, "DigSig") == !canSign
                    && PdfRequirementFeatures.IsAbsent(store, "DigSigValidation") == !canValidate
                    && PdfRequirementFeatures.IsAbsent(store, "DigSigMDP") == !canValidate
                    && !PdfRequirementFeatures.IsAbsent(store, string.Create(CultureInfo.InvariantCulture, $"Vendor{id}"));
            },
            iter: Samples);
}
