// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the attached MAC written by the signing entry point on an encrypted PDF.</summary>
public sealed class PdfSigningMacFuzzTests
{
    /// <summary>The number of encrypted documents signed.</summary>
    private const int Samples = 8;

    /// <summary>The original and new revisions.</summary>
    private const int RevisionCount = 2;

    /// <summary>Both the original standalone MAC and the signature-attached MAC authenticate their own revision.</summary>
    /// <param name="cancellationToken">Cancels signing and checking.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task SignedRevisionRetainsIntegrity(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            async (value, gcm) =>
            {
                var protection = MacProtection.Standard(gcm && AesGcm.IsSupported, MacProtection.MacRequired);
                var original = MacPdf.Create(protection, MacToken.Sha256, true);
                using var document = PdfDocumentReader.Open(original, AesGcmPdf.OwnerPassword);
                var options = new PdfSigningOptions { NewFieldName = $"Approval{value}", Reason = $"Review {value}" };
                var signed = await PdfDocumentSigning.SignAsync(document, options, new PdfCertificateSigner(SignatureFixtures.Signer), cancellationToken);
                using var reopened = PdfDocumentReader.Open(signed.Bytes, AesGcmPdf.OwnerPassword);
                var integrity = await PdfDocumentMac.GetIntegrityAsync(reopened, cancellationToken);
                await Assert.That(signed.Bytes.AsSpan().StartsWith(original)).IsTrue();
                await Assert.That(integrity.Revisions.Count).IsEqualTo(RevisionCount);
                await Assert.That(integrity.Status).IsEqualTo(PdfMacStatus.Valid);
                await Assert.That(integrity.Revisions.All(static revision => revision.Status == PdfMacStatus.Valid)).IsTrue();
                var independent = MacChecker.Check(signed.Bytes, protection.FileKey, MacProtection.Salt);
                await Assert.That(independent.Count).IsEqualTo(RevisionCount);
                await Assert.That(independent.All(static revision => revision.Holds)).IsTrue();
                await Assert.That(independent[^1].Location).IsEqualTo("AttachedToSig");
            },
            iter: Samples);
}
