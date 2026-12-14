// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Signatures;

/// <summary>Tests for the explanations given when a signature's digest, algorithm or ISO/TS 32002 rule stops it being checked.</summary>
public sealed class CmsCheckTextTests
{
    /// <summary>A digest this computer cannot compute is named in the explanation.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnavailableDigestIsNamed() =>
        await Assert.That(CmsCheckText.Describe(CmsDigestAlgorithm.Sha3_512, CmsDigestStatus.NotAvailable, null))
            .IsEqualTo("This computer cannot compute the SHA3-512 digest the signature uses, so the signature could not be checked.");

    /// <summary>SHAKE256 with parameters PDF does not allow says only the 512-bit form is allowed.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DisallowedShake256NamesTheAllowedForm() =>
        await Assert.That(CmsCheckText.Describe(CmsDigestAlgorithm.Shake256, CmsDigestStatus.NotAllowed, null)).Contains("only the 512-bit form is allowed");

    /// <summary>Any other digest PDF does not allow is named.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OtherDisallowedDigestIsNamed() =>
        await Assert.That(CmsCheckText.Describe(CmsDigestAlgorithm.Shake128, CmsDigestStatus.NotAllowed, null))
            .IsEqualTo("The signature uses SHAKE128, which PDF does not allow. The signature is not valid.");

    /// <summary>An unknown digest shows its OID, and an available digest needs no explanation.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnknownDigestShowsItsOid()
    {
        await Assert.That(CmsCheckText.Describe(CmsDigestAlgorithm.Unknown, CmsDigestStatus.Unknown, "1.2.3.4")).Contains("(1.2.3.4)");
        await Assert.That(CmsCheckText.Describe(CmsDigestAlgorithm.Sha256, CmsDigestStatus.Available, null)).IsEmpty();
    }

    /// <summary>An algorithm that cannot be checked names the digest it is used with.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnsupportedSignatureNamesItsDigest() =>
        await Assert.That(CmsCheckText.UnsupportedSignature(CmsDigestAlgorithm.Sha384)).StartsWith("The signature uses a SHA-384 signature algorithm or elliptic curve");

    /// <summary>Each ISO/TS 32002 rule a signer breaks has its own explanation, and only those statuses count as rule violations.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RuleViolationsAreExplained()
    {
        await Assert.That(CmsCheckText.Rule(CmsSignatureStatus.CurveDigestNotAllowed, CmsDigestAlgorithm.Sha1)).Contains("with SHA-1, a combination PDF does not allow");
        await Assert.That(CmsCheckText.Rule(CmsSignatureStatus.UnnamedCurve, CmsDigestAlgorithm.Sha256)).Contains("explicit parameters instead of a named curve");
        await Assert.That(CmsCheckText.Rule(CmsSignatureStatus.DigestMismatch, CmsDigestAlgorithm.Sha256)).Contains("ISO/TS 32002, 5.1.4");
        await Assert.That(CmsCheckText.Rule(CmsSignatureStatus.Valid, CmsDigestAlgorithm.Sha256)).IsEmpty();
        await Assert.That(CmsCheckText.IsRuleViolation(CmsSignatureStatus.UnnamedCurve)).IsTrue();
        await Assert.That(CmsCheckText.IsRuleViolation(CmsSignatureStatus.Unsupported)).IsFalse();
    }
}
