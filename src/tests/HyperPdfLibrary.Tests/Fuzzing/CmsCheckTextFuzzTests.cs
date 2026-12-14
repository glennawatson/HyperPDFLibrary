// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that CMS diagnostics describe the digest or rule associated with the result.</summary>
public sealed class CmsCheckTextFuzzTests
{
    /// <summary>The diagnostic identifies the supplied digest or its OID, and a usable digest has no diagnostic.</summary>
    [Test]
    public void DigestDiagnosticMatchesStatus() =>
        Gen.Select(Gen.Enum<CmsDigestAlgorithm>(), Gen.Enum<CmsDigestStatus>(), Gen.String).Sample(static (digest, status, oid) =>
        {
            var message = CmsCheckText.Describe(digest, status, oid);
            var name = CmsDigests.Name(digest);
            return CmsCheckText.UnsupportedSignature(digest).Contains(name, StringComparison.Ordinal) && status switch
            {
                CmsDigestStatus.Available => message.Length == 0,
                CmsDigestStatus.Unknown => message.Contains($"({oid})", StringComparison.Ordinal),
                _ => message.Contains(name, StringComparison.Ordinal),
            };
        });

    /// <summary>Only violations of the curve and digest rules produce rule diagnostics.</summary>
    [Test]
    public void RuleDiagnosticMatchesViolation() =>
        Gen.Select(Gen.Enum<CmsDigestAlgorithm>(), Gen.Enum<CmsSignatureStatus>()).Sample(static (digest, status) =>
        {
            var message = CmsCheckText.Rule(status, digest);
            var violation = status is CmsSignatureStatus.CurveDigestNotAllowed or CmsSignatureStatus.UnnamedCurve or CmsSignatureStatus.DigestMismatch;
            return CmsCheckText.IsRuleViolation(status) == violation && (message.Length != 0) == violation
                && (status != CmsSignatureStatus.CurveDigestNotAllowed || message.Contains(CmsDigests.Name(digest), StringComparison.Ordinal));
        });

    /// <summary>The SHAKE256 rejection identifies the required output length rather than describing the digest as forbidden.</summary>
    [Test]
    public void RejectedShakeLengthExplainsFixedLength() =>
        Gen.String.Sample(static oid => CmsCheckText.Describe(CmsDigestAlgorithm.Shake256, CmsDigestStatus.NotAllowed, oid)
            .Contains("512-bit", StringComparison.Ordinal));
}
