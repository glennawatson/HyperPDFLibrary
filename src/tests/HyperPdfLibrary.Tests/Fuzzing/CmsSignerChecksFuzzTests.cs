// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks independently signed CMS messages against their original and altered content.</summary>
public sealed class CmsSignerChecksFuzzTests
{
    /// <summary>The number of generated content changes per property.</summary>
    private const int Samples = 12;

    /// <summary>An unknown digest is unsupported and a SHAKE signer without its parsed layout or certificate cannot verify.</summary>
    [Test]
    public void SignerRequiresRecognizedDigestAndKey() =>
        FuzzInputs.Bytes.Sample(
            static bytes =>
            {
                var certificate = SignatureFixtures.Signer;
                var unsupported = ShakeTestSigner.SignWithDigestOid(bytes, certificate, "1.2.3.4");
                var unknown = Signer(unsupported, bytes);
                var refused = CmsSignerChecks.CheckDetached(unsupported, unknown, bytes, certificate, []);
                var shake = ShakeTestSigner.SignWithDigestOid(bytes, certificate, CmsDigests.Shake256Oid);
                var signer = Signer(shake, bytes);
                var incomplete = CmsSignerChecks.CheckDetached([], signer, bytes, certificate, []);
                var noKey = CmsSignerChecks.CheckDetached(shake, signer, bytes, null, []);
                var expected = Shake256.IsSupported ? CmsSignatureStatus.Invalid : CmsSignatureStatus.Unsupported;
                return refused.Signature == CmsSignatureStatus.Unsupported && refused.DigestStatus == CmsDigestStatus.Unknown
                    && incomplete.Signature == CmsSignatureStatus.Invalid && noKey.Signature == expected;
            },
            iter: Samples);

    /// <summary>Checks the standard signer's own certificate when a detached certificate was not supplied.</summary>
    [Test]
    public void StandardSignerCanUseItsOwnCertificate() =>
        FuzzInputs.Bytes.Sample(
            static bytes =>
            {
                byte[] content = [0, .. bytes];
                var cms = new SignedCms(new ContentInfo(content), true);
                cms.ComputeSignature(new(SignatureFixtures.Signer) { IncludeOption = X509IncludeOption.EndCertOnly });
                var encoded = cms.Encode();
                var signer = Signer(encoded, content);
                var result = CmsSignerChecks.CheckDetached(encoded, signer, content, null, []);
                content[0] = 1;
                var wrong = Signer(encoded, content);
                return result.Signature == CmsSignatureStatus.Valid
                    && CmsSignerChecks.CheckDetached([], wrong, content, SignatureFixtures.Signer, []).Signature == CmsSignatureStatus.Invalid;
            },
            iter: Samples);

    /// <summary>Detached signatures bind every content byte for ECDSA, Ed25519 and Ed448.</summary>
    [Test]
    public void DetachedSignatureBindsContent() =>
        Gen.Select(Gen.UInt, Gen.Byte[1, byte.MaxValue]).Sample(
            static (index, change) =>
            {
                var original = Sha3Signatures.Prepare().SignedBytes;
                var edited = original.ToArray();
                edited[(int)(index % (uint)edited.Length)] ^= change;
                return Checks("p256-sha256", "p256", original, edited, true)
                    && Checks("ed25519", "ed25519", original, edited, true)
                    && Checks("ed448", "ed448", original, edited, Shake256.IsSupported);
            },
            iter: Samples);

    /// <summary>The certificate and CMS digest must form an allowed pair, even when the signature matches the original content.</summary>
    [Test]
    public void DisallowedCurveDigestDoesNotValidate() =>
        Gen.Bool.Sample(static smaller =>
        {
            var key = smaller ? "p256" : "p384";
            var algorithm = smaller ? "sha512" : "sha256";
            using var certificate = EcSignatures.Certificate($"{key}.crt");
            var der = EcSignatures.Signature($"{key}-{algorithm}.p7s");
            var bytes = Sha3Signatures.Prepare().SignedBytes;
            var check = CmsSignerChecks.CheckDetached(der, Signer(der, bytes), bytes, certificate, []);
            return check.DigestStatus == CmsDigestStatus.Available && check.Signature == CmsSignatureStatus.CurveDigestNotAllowed;
        });

    /// <summary>An enveloped signature is checked against its embedded content and can find its matching certificate.</summary>
    [Test]
    public void EnvelopedSignatureFindsSigner() =>
        FuzzInputs.Bytes.Sample(
            static bytes =>
            {
                var cms = new SignedCms(new ContentInfo([0, .. bytes]));
                cms.ComputeSignature(new(SignatureFixtures.Signer) { IncludeOption = X509IncludeOption.EndCertOnly });
                var der = cms.Encode();
                var decoded = new SignedCms();
                decoded.Decode(der);
                var signer = decoded.SignerInfos[0];
                var extra = new X509Certificate2Collection(SignatureFixtures.Signer);
                var result = CmsSignerChecks.CheckEnveloped(der, signer, SignatureFixtures.Signer, extra);
                return result.Signature == CmsSignatureStatus.Valid && ReferenceEquals(CmsSignerChecks.Find(signer.SignerIdentifier, extra), SignatureFixtures.Signer)
                    && CmsSignerChecks.Find(signer.SignerIdentifier, []) is null;
            },
            iter: Samples);

    /// <summary>Reads the signer of a detached message.</summary>
    /// <param name="der">The encoded signed data.</param>
    /// <param name="bytes">The data expected to have been signed.</param>
    /// <returns>The decoded signer.</returns>
    private static SignerInfo Signer(byte[] der, byte[] bytes)
    {
        var container = new SignedCms(new ContentInfo(bytes), true);
        container.Decode(der);
        return container.SignerInfos[0];
    }

    /// <summary>Checks a known signature then repeats verification after a generated change in the detached input.</summary>
    /// <param name="name">The embedded signature name.</param>
    /// <param name="key">The embedded certificate name.</param>
    /// <param name="original">The signed content.</param>
    /// <param name="edited">The same content with one changed byte.</param>
    /// <param name="supported">Whether this platform can compute the digest.</param>
    /// <returns>Whether the reported statuses match the independently signed message.</returns>
    private static bool Checks(string name, string key, byte[] original, byte[] edited, bool supported)
    {
        using var certificate = EcSignatures.Certificate($"{key}.crt");
        var der = EcSignatures.Signature($"{name}.p7s");
        return Status(original) == (supported ? CmsSignatureStatus.Valid : CmsSignatureStatus.Unsupported)
            && Status(edited) == (supported ? CmsSignatureStatus.Invalid : CmsSignatureStatus.Unsupported);

        CmsSignatureStatus Status(byte[] content)
        {
            var cms = new SignedCms(new ContentInfo(content), true);
            cms.Decode(der);
            return CmsSignerChecks.CheckDetached(der, cms.SignerInfos[0], content, certificate, []).Signature;
        }
    }
}
