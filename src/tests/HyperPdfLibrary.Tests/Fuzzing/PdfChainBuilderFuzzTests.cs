// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks offline trust decisions and the paths retained when a platform cannot build a chain.</summary>
public sealed class PdfChainBuilderFuzzTests
{
    /// <summary>The store can supply an issuer without making it trusted. Only explicit roots add trust.</summary>
    [Test]
    public void TrustAndIssuerCandidatesAreSeparate()
    {
        using var root = PdfSigning.CreateCertificate("Property CA", null, true, TimeProvider.System);
        using var leaf = PdfSigning.CreateCertificate("Property signer", root, false, TimeProvider.System);
        var at = new DateTimeOffset(leaf.NotBefore.ToUniversalTime()).AddHours(1);
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample((provide, trust, online) =>
        {
            var store = PdfSecurityStore.Empty with { Certificates = provide ? [root.RawData, [0]] : [[0]] };
            var context = CmsContext.Create(store, new() { TrustedRoots = trust ? [root] : [] });
            try
            {
                var policy = new X509ChainPolicy();
                PdfChainBuilder.Configure(policy, [leaf], context with { Options = context.Options with { AllowNetwork = online } }, at);
                var result = PdfChainBuilder.Build(leaf, [], context, at);
                try
                {
                    return result.IsTrusted == trust && result.VerifiedAt == at && result.Certificates[0].Thumbprint == leaf.Thumbprint
                        && (result.Certificates.Length > 1) == (provide || trust) && context.StoreCertificates.Count == (provide ? 1 : 0)
                        && policy.DisableCertificateDownloads != online && policy.RevocationMode == (online ? X509RevocationMode.Online : X509RevocationMode.NoCheck)
                        && policy.ExtraStore.Count == context.StoreCertificates.Count + 1 && policy.CustomTrustStore.Count == (trust ? 1 : 0)
                        && policy.VerificationTime == at.UtcDateTime && !policy.VerificationTimeIgnored;
                }
                finally
                {
                    foreach (var certificate in result.Certificates)
                    {
                        certificate.Dispose();
                    }
                }
            }
            finally
            {
                foreach (var certificate in context.StoreCertificates)
                {
                    certificate.Dispose();
                }
            }
        });
    }

    /// <summary>The Windows chain engine does not accept Edwards keys. Both signing and validation return independently owned leaf copies.</summary>
    [Test]
    public void UnsupportedKeyIsPreservedButNeverTrusted() =>
        Gen.OneOf("ed25519.crt", "ed448.crt").Sample(static name =>
        {
            using var leaf = EcSignatures.Certificate(name);
            var supported = CmsChainSupport.CanBuild(leaf, true);
            var at = DateTimeOffset.UnixEpoch;
            var context = CmsContext.Create(PdfSecurityStore.Empty, PdfSignatureValidationOptions.Default);
            var result = PdfChainBuilder.Build(leaf, [], context, at, supported);
            using var copy = result.Certificates.Single();
            using var embedded = PdfCertificateChains.Build(leaf, [], supported).Single();
            return !result.IsTrusted && result.Status == X509ChainStatusFlags.PartialChain && result.Revocation == PdfRevocationStatus.Unknown
                && result.VerifiedAt == at && copy.Thumbprint == leaf.Thumbprint && embedded.Thumbprint == leaf.Thumbprint && !ReferenceEquals(copy, leaf);
        });
}
