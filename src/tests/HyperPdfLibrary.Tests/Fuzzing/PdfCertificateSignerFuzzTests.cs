// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks signatures against the cryptography provider independently of the PDF and CMS writers.</summary>
public sealed class PdfCertificateSignerFuzzTests
{
    /// <summary>Number of messages to sign with each padding mode.</summary>
    private const int Samples = 12;

    /// <summary>The signer identifies its public certificate, and only the unmodified bytes verify with the declared algorithm.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public async Task PublicKeysVerifyBothSigningEntryPoints(CancellationToken cancellationToken)
    {
        using var elliptic = ShakeTestSigner.CreateEcdsaCertificate("Signing property");
        var ellipticSigner = new PdfCertificateSigner(elliptic);
        var pkcs = new PdfCertificateSigner(SignatureFixtures.Signer);
        var pss = new PdfCertificateSigner(SignatureFixtures.Signer, true);
        await FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                using var rsa = SignatureFixtures.Signer.GetRSAPublicKey()!;
                using var ec = elliptic.GetECDsaPublicKey()!;
                foreach (var signer in new[] { pkcs, pss, ellipticSigner })
                {
                    var rsaPadding = signer == pss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;
                    var signature = await signer.SignAsync(bytes, PdfDigestMethod.Sha256, cancellationToken);
                    var identity = PdfSignerIdentity.From(signer);
                    await Assert.That(identity.Algorithm).IsEqualTo(signer.Algorithm);
                    await Assert.That(identity.Certificates).IsSameReferenceAs(signer.Certificates);
                    await Assert.That(Verify(bytes)).IsTrue();
                    await Assert.That(Verify([.. bytes, 0])).IsFalse();

                    bool Verify(byte[] content) => signer == ellipticSigner
                        ? ec.VerifyData(content, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)
                        : rsa.VerifyData(content, signature, HashAlgorithmName.SHA256, rsaPadding);
                }

                await Assert.That(() => pkcs.Sign(bytes, PdfDigestMethod.Unknown)).Throws<NotSupportedException>();
            },
            iter: Samples,
            threads: 1);
    }
}
