// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks a signed revision and a later edit against independently selected certification and field permissions.</summary>
public sealed class PdfSignatureValidatorFuzzTests
{
    /// <summary>The number of incremental edits to sign and reopen.</summary>
    private const int Samples = 24;

    /// <summary>Changes to fields, pages and annotations leave the original signature intact, but have different permission requirements.</summary>
    [Test]
    public void OriginalSignatureAndPermissionAreIndependent() =>
        Gen.Select(Gen.Enum<PdfMdpPermission>(), Gen.Bool, Gen.OneOf(PdfModificationKinds.Pages, PdfModificationKinds.Annotation, PdfModificationKinds.FormFill)).Sample(Check, iter: Samples);

    /// <summary>A certification with no permission allows forms and signing, and a signed revision that cannot be read is one other change.</summary>
    [Test]
    public void UnreadableRevisionsAndUnsetCertificationsHaveDefaults() =>
        Gen.Select(Gen.Enum<PdfMdpPermission>(), Gen.Int[1, 8]).Sample(static (permission, end) =>
        {
            var field = new PdfSignatureField(1, [], [], string.Empty, string.Empty, null);
            var details = new PdfSignatureDetails(field, "signature", PdfSignatureFormat.Pkcs7Detached, true, permission, null, null, null, string.Empty, string.Empty, string.Empty, null, []);
            var expected = permission == PdfMdpPermission.None ? PdfMdpPermission.FormFillAndSign : permission;
            using var document = PdfDocumentReader.Open(SignatureSamples.Unsigned(), null);
            var changes = PdfSignatureValidator.Changes(document, end);
            return PdfSignatureValidator.CertificationPermission(details) == expected && changes is [{ Kind: PdfModificationKinds.Other, ObjectNumber: 0 }];
        });

    /// <summary>Signs with the selected permissions before applying exactly one change.</summary>
    /// <param name="permission">The certification level.</param>
    /// <param name="locked">Whether the text field is locked.</param>
    /// <param name="kind">The change to apply after signing.</param>
    /// <returns>Whether the reporting and permission checks match the known edit.</returns>
    private static bool Check(PdfMdpPermission permission, bool locked, PdfModificationKinds kind)
    {
        var signed = SignatureSamples.Signed(SignatureFixtures.Signer, (int)permission, locked ? "<< /Action /Include /Fields [(Name)] >>" : string.Empty);
        var file = kind switch
        {
            PdfModificationKinds.Pages => SignatureSamples.ChangePage(signed),
            PdfModificationKinds.Annotation => SignatureSamples.AddAnnotation(signed),
            _ => SignatureSamples.FillForm(signed),
        };
        var report = SignatureFixtures.ValidateSingle(file);
        try
        {
            return CoversOriginal(report, signed.LongLength) && report.ChangeKinds == kind
                && report.PermittedByMdp == IsAllowed(kind, permission, locked) && report.Signature.DocMdp == permission;
        }
        finally
        {
            report.Signer?.Dispose();
            foreach (var certificate in report.Chain!.Certificates)
            {
                certificate.Dispose();
            }
        }
    }

    /// <summary>Checks the document and digest coverage of the original revision.</summary>
    /// <param name="report">The checked signature.</param>
    /// <param name="length">The signed revision length.</param>
    /// <returns>Whether only the original revision is covered.</returns>
    private static bool CoversOriginal(PdfSignatureValidationReport report, long length) =>
        report.ModifiedAfterSigning && !report.CoversWholeDocument && report.SignatureValid && report.DigestValid
        && report.ByteRange.IsValid && report.ByteRange.SignedEnd == length;

    /// <summary>Decides whether the certification and lock permit the chosen edit.</summary>
    /// <param name="kind">The change.</param>
    /// <param name="permission">The certification level.</param>
    /// <param name="locked">Whether the field is locked.</param>
    /// <returns>Whether the edit is permitted.</returns>
    private static bool IsAllowed(PdfModificationKinds kind, PdfMdpPermission permission, bool locked) => kind switch
    {
        PdfModificationKinds.Pages => permission == PdfMdpPermission.None,
        PdfModificationKinds.Annotation => permission is PdfMdpPermission.None or PdfMdpPermission.AnnotateFormFillAndSign,
        _ => !locked && permission != PdfMdpPermission.NoChanges,
    };
}
