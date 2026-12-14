// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks SHAKE signatures created by the independent test signer over generated messages.</summary>
public sealed class CmsShakeSignaturesFuzzTests
{
    /// <summary>The number of messages signed with each kind of key.</summary>
    private const int Samples = 6;

    /// <summary>The message-digest signed attribute.</summary>
    private const string DigestAttribute = "1.2.840.113549.1.9.4";

    /// <summary>Raw SHAKE256 signatures are over the content hash when there is no signed attribute set.</summary>
    [Test]
    public void RawSignatureBindsContentHash()
    {
        Sha3SignatureValidationTests.RequireDigest(PdfDigestMethod.Shake256);
        using var certificate = ShakeTestSigner.CreateEcdsaCertificate("Raw signature");
        using var key = certificate.GetECDsaPrivateKey()!;
        var algorithm = ShakeTestSigner.Identifier("1.3.6.1.5.5.7.6.33");
        var bareKey = ShakeTestSigner.Identifier("1.2.840.10045.2.1");
        var rsa = ShakeTestSigner.Identifier("1.3.6.1.5.5.7.6.31");
        var rsaWithParameter = ShakeTestSigner.IdentifierWithNull(ShakeTestSigner.RsaPssShake256Oid);
        var otherAlgorithm = ShakeTestSigner.Identifier(CmsDigests.Sha256Oid);
        var released = X509CertificateLoader.LoadCertificate(certificate.RawData);
        released.Dispose();
        FuzzInputs.Bytes.Sample(
            bytes =>
            {
                var digest = Shake256.HashData(bytes, CmsDigests.MaxLength);
                var signature = key.SignHash(digest, DSASignatureFormat.Rfc3279DerSequence);
                return CheckRaw(algorithm, certificate) == CmsSignatureStatus.Valid && CheckRaw(bareKey, certificate) == CmsSignatureStatus.Valid
                    && CheckRaw(algorithm, SignatureFixtures.Signer) == CmsSignatureStatus.Invalid && CheckRaw(rsa, certificate) == CmsSignatureStatus.Invalid
                    && CheckRaw(algorithm, released) == CmsSignatureStatus.Invalid
                    && CheckRaw(rsaWithParameter, certificate) == CmsSignatureStatus.Unsupported && CheckRaw(otherAlgorithm, certificate) == CmsSignatureStatus.Unsupported
                    && CheckRaw([], certificate) == CmsSignatureStatus.Unsupported && CheckRaw([0x30, 0], certificate) == CmsSignatureStatus.Unsupported
                    && CheckRaw([0x30, 0x02, 0x05, 0], certificate) == CmsSignatureStatus.Unsupported;

                CmsSignatureStatus CheckRaw(byte[] identifier, X509Certificate2 signer)
                {
                    byte[] encoded = [.. identifier, .. signature];
                    var layout = new CmsSignerLayout(default, default, 0..identifier.Length, identifier.Length.., default);
                    return CmsShakeSignatures.Verify(encoded, layout, bytes, signer);
                }
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>The digest must be present as an octet string with the SHAKE output length, not just an attribute identifier.</summary>
    [Test]
    public void AttributeMustContainDigest() =>
        Gen.Byte.Array[0, Samples].Sample(static bytes =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSetOf())
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(DigestAttribute);
                    using (writer.PushSetOf())
                    {
                        writer.WriteOctetString(bytes);
                    }
                }
            }

            var complete = writer.Encode();
            return CmsShakeSignatures.TryFindMessageDigest(complete, out var found) && found.SequenceEqual(bytes)
                && !CmsShakeSignatures.MessageDigestMatches(complete, bytes) && !CmsShakeSignatures.MessageDigestMatches([], bytes)
                && !CmsShakeSignatures.TryFindMessageDigest([0x31, 0x02, 0x30, 0], out _)
                && !CmsShakeSignatures.TryFindMessageDigest([0x31, 0x0D, 0x30, 0x0B, 0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x09, 0x04], out _);
        });

    /// <summary>RSA-PSS and ECDSA bind the supplied content. Making these signatures needs a platform with SHAKE256.</summary>
    [Test]
    public void DetachedSignaturesBindGeneratedBytes()
    {
        Sha3SignatureValidationTests.RequireDigest(PdfDigestMethod.Shake256);
        using var elliptic = ShakeTestSigner.CreateEcdsaCertificate("Property signer");
        FuzzInputs.Bytes.Sample(
            bytes =>
            {
                byte[] content = [0, .. bytes];
                var rsa = SignatureFixtures.Signer;
                var pss = ShakeTestSigner.SignRsaPss(content, rsa);
                var ec = ShakeTestSigner.SignEcdsa(content, elliptic, ShakeTestSigner.Identifier(ShakeTestSigner.Shake256Oid));
                var forbidden = ShakeTestSigner.SignEcdsa(content, elliptic, ShakeTestSigner.IdentifierWithNull(ShakeTestSigner.Shake256Oid));
                if (Check(forbidden, ReadSigner(forbidden, content), content, elliptic) != CmsSignatureStatus.Unsupported)
                {
                    return false;
                }

                var pssSigner = ReadSigner(pss, content);
                var ellipticSigner = ReadSigner(ec, content);
                var original = Check(pss, pssSigner, content, rsa) == CmsSignatureStatus.Valid && Check(ec, ellipticSigner, content, elliptic) == CmsSignatureStatus.Valid;
                content[0] = 1;
                return original && Check(pss, pssSigner, content, rsa) == CmsSignatureStatus.Invalid && Check(ec, ellipticSigner, content, elliptic) == CmsSignatureStatus.Invalid;
            },
            iter: Samples);
    }

    /// <summary>Gets the first signer of a detached signature.</summary>
    /// <param name="der">The CMS container.</param>
    /// <param name="content">The detached content.</param>
    /// <returns>The decoded signer.</returns>
    private static SignerInfo ReadSigner(byte[] der, byte[] content)
    {
        var cms = new SignedCms(new ContentInfo(content), true);
        cms.Decode(der);
        return cms.SignerInfos[0];
    }

    /// <summary>Verifies the signer with a supplied certificate.</summary>
    /// <param name="der">The CMS container.</param>
    /// <param name="signer">The signer to check.</param>
    /// <param name="content">The content under test.</param>
    /// <param name="certificate">The signing certificate.</param>
    /// <returns>The reported signature status.</returns>
    private static CmsSignatureStatus Check(byte[] der, SignerInfo signer, byte[] content, X509Certificate2 certificate) =>
        CmsSignerChecks.CheckDetached(der, signer, content, certificate, []).Signature;
}
