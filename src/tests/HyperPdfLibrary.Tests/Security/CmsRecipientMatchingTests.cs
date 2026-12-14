// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>Checks matching a recipient by subject key identifier when the certificate has no identifier extension.</summary>
public sealed class CmsRecipientMatchingTests
{
    /// <summary>The RSA key size of the test certificate.</summary>
    private const int KeySize = 2048;

    /// <summary>A certificate without the extension matches the SHA-1 of its public key bits that RFC 5280 4.2.1.2 describes, and nothing else.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CertificateWithoutExtensionMatchesItsPublicKeyHash()
    {
        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest("CN=Recipient", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(1));
        var identity = new CmsRecipientIdentity(certificate, ReadOnlyMemory<byte>.Empty, ReadOnlyMemory<byte>.Empty);
        var expected = Sha1Digest.Compute(certificate.PublicKey.EncodedKeyValue.RawData);
        var other = (byte[])expected.Clone();
        other[0] ^= 1;

        await Assert.That(certificate.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Any()).IsFalse();
        await Assert.That(CmsRecipientMatching.SubjectKeyMatches(expected, identity)).IsTrue();
        await Assert.That(CmsRecipientMatching.SubjectKeyMatches(other, identity)).IsFalse();
    }
}
