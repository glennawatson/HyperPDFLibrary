// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a signature whose digest may not be used, or that breaks an ISO/TS 32002 rule, is never valid.</summary>
public sealed class PdfCmsRefusalFuzzTests
{
    /// <summary>The number of generated messages to sign, as each one makes a signature.</summary>
    private const int Samples = 8;

    /// <summary>The SHAKE128 identifier, which no PDF signature may use.</summary>
    private const string Shake128Oid = "2.16.840.1.101.3.4.2.11";

    /// <summary>The time the test certificates are made around.</summary>
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    /// <summary>A digest the standards do not allow, or that nothing names, is reported and nothing is valid.</summary>
    [Test]
    public void RefusedDigestsAreNeverValid() =>
        Gen.Select(Gen.Byte.Array[1, Samples], Gen.Bool).Sample(
            static (content, named) =>
            {
                var encoded = ShakeTestSigner.SignWithDigestOid(content, SignatureFixtures.Signer, named ? Shake128Oid : "1.2.3.4");
                var result = Verify(content, encoded);
                return result.Status == (named ? PdfCmsStatus.DigestNotAllowed : PdfCmsStatus.Unsupported)
                    && !result.DigestValid && !result.SignatureValid && result.Detail.Length > 0;
            },
            iter: Samples);

    /// <summary>A P-384 signature over a SHA-256 digest breaks the curve rule.</summary>
    [Test]
    public void BrokenCurveRuleIsNeverValid() =>
        Gen.Byte.Array[1, Samples].Sample(
            static content =>
            {
                using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
                var request = new CertificateRequest("CN=Curve", key, HashAlgorithmName.SHA384);
                using var certificate = request.CreateSelfSigned(Now.AddYears(-1), Now.AddYears(1));
                var cms = new SignedCms(new(content), true);
                cms.ComputeSignature(new(certificate) { DigestAlgorithm = new("2.16.840.1.101.3.4.2.1") }, true);
                var result = Verify(content, cms.Encode());
                return result.Status == PdfCmsStatus.CurveDigestNotAllowed && !result.SignatureValid && !result.DigestValid;
            },
            iter: Samples);

    /// <summary>Every digest status and broken rule maps to its own container status.</summary>
    [Test]
    public void MapsEveryStatus() =>
        Gen.Select(Gen.Enum<CmsDigestStatus>(), Gen.Enum<CmsSignatureStatus>()).Sample(static (digest, signature) =>
        {
            var expected = digest switch
            {
                CmsDigestStatus.Available => PdfCmsStatus.Checked,
                CmsDigestStatus.NotAllowed => PdfCmsStatus.DigestNotAllowed,
                _ => PdfCmsStatus.Unsupported,
            };
            var rule = signature switch
            {
                CmsSignatureStatus.UnnamedCurve => PdfCmsStatus.UnnamedCurve,
                CmsSignatureStatus.DigestMismatch => PdfCmsStatus.DigestMismatch,
                _ => PdfCmsStatus.CurveDigestNotAllowed,
            };
            return PdfCmsVerifier.StatusOf(digest) == expected && PdfCmsVerifier.RuleStatus(signature) == rule;
        });

    /// <summary>Checks a detached signature over some bytes.</summary>
    /// <param name="file">The signed bytes.</param>
    /// <param name="encoded">The container.</param>
    /// <returns>The result.</returns>
    private static PdfCmsResult Verify(byte[] file, byte[] encoded)
    {
        var field = new PdfSignatureField(1, encoded, [0, file.Length], string.Empty, string.Empty, null);
        var details = new PdfSignatureDetails(field, "signature", PdfSignatureFormat.Pkcs7Detached, false, default, null, null, null, string.Empty, string.Empty, string.Empty, null, []);
        var context = new CmsContext(PdfSecurityStore.Empty, [], new());
        using var source = new MemoryPdfByteSource(file);
        return PdfCmsVerifier.Verify(details, new(PdfByteRangeStatus.Valid, file.Length, file.Length, 0, true), source, context);
    }
}
