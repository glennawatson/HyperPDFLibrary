// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks revision, security store and signature reads against the entries stored in the catalog.</summary>
public sealed class PdfDocumentSignatureValidationFuzzTests
{
    /// <summary>Usage rights come only from UR3, and repeated revision and signature reads share their cached data.</summary>
    [Test]
    public void UsageRightsAndSignaturesComeFromTheirOwnEntries() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (perms, rights, options) =>
        {
            var permissions = perms ? $"/Perms << {(rights ? "/UR3 5 0 R" : string.Empty)} >>" : string.Empty;
            using var doc = StructureDocuments.Open(
                $"/AcroForm << /Fields [4 0 R] >> {permissions}",
                "<< /FT /Sig /T (approval) /V 5 0 R >>",
                "<< /Type /Sig /Contents <00> /Reference [<< /TransformMethod /UR3 /TransformParams << /Form [/FillIn] /Msg (sample) >> >>] >>");
            var details = PdfDocumentSignatureValidation.GetSignatureDetails(doc);
            var report = options ? PdfDocumentSignatureValidation.ValidateSignatures(doc, new()) : PdfDocumentSignatureValidation.ValidateSignatures(doc);
            var revisions = PdfDocumentSignatureValidation.GetRevisions(doc);
            var dss = PdfDocumentSignatureValidation.GetSecurityStore(doc);
            var granted = PdfDocumentSignatureValidation.GetUsageRights(doc);
            return details.Count == 1 && details[0].FieldName == "approval" && details[0].IsSigned && report.Single().Signature.FieldName == details[0].FieldName
                && (granted?.Message == "sample") == (perms && rights) && revisions.Count == 1 && !dss.HasRevocationData
                && ReferenceEquals(revisions, PdfDocumentSignatureValidation.GetRevisions(doc)) && ReferenceEquals(details, PdfDocumentSignatureValidation.GetSignatureDetails(doc))
                && ReferenceEquals(dss, PdfDocumentSignatureValidation.GetSecurityStore(doc));
        });
}
