// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks named curve and digest compatibility before public-key signature verification.</summary>
public sealed class CmsEcRulesFuzzTests
{
    /// <summary>The number of draws over the curve and digest combinations.</summary>
    private const int Samples = 24;

    /// <summary>Key type and digest constraints are distinguished from missing or unsupported named curves.</summary>
    /// <remarks>The final platform-support outcome for a particular named curve depends on the OS cryptography provider.</remarks>
    [Test]
    public void KeyAndCurveRulesAgree() =>
        Gen.Bool.Sample(
            static allowed =>
            {
                using var p256 = EcSignatures.Certificate("p256.crt");
                var rsa = SignatureFixtures.Signer;
                var digest = allowed ? CmsDigestAlgorithm.Sha256 : CmsDigestAlgorithm.Sha512;
                var status = allowed ? CmsSignatureStatus.Valid : CmsSignatureStatus.CurveDigestNotAllowed;
                return CmsEcRules.IsEllipticCurveKey(p256) && !CmsEcRules.IsEllipticCurveKey(rsa)
                    && CmsEcRules.PlatformStatus(CmsEcCurve.Other) == CmsSignatureStatus.Unsupported
                    && CmsEcRules.CheckSigner(p256, digest) == status && CmsEcRules.CheckSigner(rsa, digest) == CmsSignatureStatus.Valid
                    && CmsEcRules.CheckCurveSigner([], digest) == CmsSignatureStatus.UnnamedCurve
                    && CmsEcRules.CheckCurveSigner([0x05, 0], digest) == CmsSignatureStatus.UnnamedCurve
                    && CmsEcRules.CheckCurveSigner([0x06, 1, 0x2a], digest) == CmsSignatureStatus.Unsupported;
            },
            iter: Samples);

    /// <summary>Either Edwards key rejects the other algorithm and accepts only the digest assigned to it.</summary>
    [Test]
    public void EdwardsKeyAndDigestMustMatch() =>
        Gen.Bool.Sample(
            static use448 =>
            {
                var right = use448 ? "ed448" : "ed25519";
                var wrong = use448 ? "ed25519" : "ed448";
                using var matching = EcSignatures.Certificate($"{right}.crt");
                using var other = EcSignatures.Certificate($"{wrong}.crt");
                var der = EcSignatures.Signature($"{right}.p7s");
                var digest = use448 ? CmsDigestAlgorithm.Shake256 : CmsDigestAlgorithm.Sha512;
                return CmsSignerReader.TryRead(der, out var layout)
                    && CmsEcRules.Check(der, layout, digest, matching) == CmsSignatureStatus.Valid
                    && CmsEcRules.Check(der, layout, digest, other) == CmsSignatureStatus.Invalid
                    && CmsEcRules.Check(der, layout, CmsDigestAlgorithm.Sha256, matching) == CmsSignatureStatus.CurveDigestNotAllowed
                    && (!use448 || CmsEcRules.Check(der, layout with { DigestAlgorithm = default }, digest, matching) == CmsSignatureStatus.CurveDigestNotAllowed);
            },
            iter: Samples);

    /// <summary>Without signed attributes a digest mismatch against the signature algorithm does not mask the key's curve rule.</summary>
    [Test]
    public void EcdsaDistinguishesAttributeDigest() =>
        Gen.Bool.Sample(
            static present =>
            {
                using var p256 = EcSignatures.Certificate("p256.crt");
                var der = EcSignatures.Signature("p256-sha256.p7s");
                if (!CmsSignerReader.TryRead(der, out var layout))
                {
                    return false;
                }

                var checkedLayout = present ? layout : layout with { SignedAttributes = default };
                return CmsEcRules.Check(der, checkedLayout, CmsDigestAlgorithm.Sha512, p256)
                    == (present ? CmsSignatureStatus.DigestMismatch : CmsSignatureStatus.CurveDigestNotAllowed);
            },
            iter: Samples);
}
