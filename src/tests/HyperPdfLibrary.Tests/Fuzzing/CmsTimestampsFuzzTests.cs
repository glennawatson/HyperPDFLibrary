// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks RFC 3161 message imprints against independently signed timestamps.</summary>
public sealed class CmsTimestampsFuzzTests
{
    /// <summary>The number of random messages to timestamp.</summary>
    private const int Samples = 12;

    /// <summary>A digest identifier that is not assigned to any algorithm this library supports.</summary>
    private const string UnknownOid = "1.2.3.4.5";

    /// <summary>An unrecognised digest arc the same encoded length as SHA-256.</summary>
    private const string UnknownSignerOid = "2.16.840.1.101.3.4.2.99";

    /// <summary>Valid timestamps name the issuing certificate and bind the exact message that was stamped.</summary>
    /// <param name="cancellationToken">Cancels timestamp creation.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public async Task TimestampBindsMessage(CancellationToken cancellationToken)
    {
        using var issuer = new TestTimestampAuthority(PdfSigning.SigningTime);
        await FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                await Check(CmsDigests.Sha256Oid, SHA256.HashData(bytes), CmsDigestAlgorithm.Sha256);
                if (Shake256.IsSupported)
                {
                    await Check(CmsDigests.Shake256Oid, Shake256.HashData(bytes, CmsDigests.MaxLength), CmsDigestAlgorithm.Shake256);
                }

                async Task Check(string oid, byte[] hash, CmsDigestAlgorithm expected)
                {
                    var encoded = await issuer.TimestampHashAsync(hash, oid, cancellationToken);
                    var token = Decode(encoded);
                    var valid = CmsTimestamps.Verify(token, bytes, [], out var authority);
                    using (authority)
                    {
                        await Assert.That(authority?.Thumbprint).IsEqualTo(issuer.Certificate.Thumbprint);
                    }

                    await Assert.That(valid).IsEqualTo(new(expected, CmsDigestStatus.Available, true, true));
                    var changed = CmsTimestamps.Verify(token, [.. bytes, 0], [], out var other);
                    other?.Dispose();
                    await Assert.That(changed).IsEqualTo(new(expected, CmsDigestStatus.Available, false, false));
                }
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>An unknown imprint digest is reported as unsupported rather than a bad signature.</summary>
    /// <param name="cancellationToken">Cancels token creation.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public async Task UnknownImprintDoesNotIdentifyAuthority(CancellationToken cancellationToken)
    {
        using var issuer = new TestTimestampAuthority(PdfSigning.SigningTime);
        await FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                var encoded = await issuer.TimestampHashAsync(SHA256.HashData(bytes), UnknownOid, cancellationToken);
                var result = CmsTimestamps.Verify(Decode(encoded), bytes, [], out var authority);
                await Assert.That(result).IsEqualTo(new(CmsDigestAlgorithm.Unknown, CmsDigestStatus.Unknown, false, false));
                await Assert.That(authority).IsNull();
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>The imprint and the signer have separate digest identifiers. A good imprint does not validate a signer with a different digest.</summary>
    /// <param name="cancellationToken">Cancels creation of the timestamp.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public async Task SignerDigestIsCheckedSeparately(CancellationToken cancellationToken)
    {
        using var issuer = new TestTimestampAuthority(PdfSigning.SigningTime);
        await FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                var original = await issuer.TimestampAsync(bytes, cancellationToken);
                foreach (var oid in new[] { CmsDigests.Shake256Oid, CmsDigests.Shake128Oid, UnknownSignerOid })
                {
                    var token = WithoutEmbeddedCertificate(original, issuer.Certificate, oid, out var expectedStatus, out var signerDigest);
                    var result = CmsTimestamps.Verify(token, bytes, [issuer.Certificate], out var authority);
                    await Assert.That(result.ImprintMatches).IsTrue();
                    await Assert.That(result.IsValid).IsFalse();
                    await Assert.That(result.DigestStatus).IsEqualTo(expectedStatus);
                    await Assert.That(result.Digest).IsEqualTo(expectedStatus == CmsDigestStatus.Available ? CmsDigestAlgorithm.Sha256 : signerDigest);
                    if (authority is not null && !ReferenceEquals(authority, issuer.Certificate))
                    {
                        authority.Dispose();
                    }

                    var changed = CmsTimestamps.Verify(token, [.. bytes, 0], [issuer.Certificate], out var other);
                    await Assert.That(changed.ImprintMatches).IsFalse();
                    await Assert.That(changed.IsValid).IsFalse();
                    if (other is not null && !ReferenceEquals(other, issuer.Certificate))
                    {
                        other.Dispose();
                    }
                }
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>A missing authority certificate and a certificate that has already been released do not validate a token.</summary>
    /// <param name="cancellationToken">Cancels issuing the token.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public async Task UnusableExternalAuthorityDoesNotValidate(CancellationToken cancellationToken)
    {
        using var issuer = new TestTimestampAuthority(PdfSigning.SigningTime);
        await FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                var cms = new SignedCms();
                cms.Decode(await issuer.TimestampAsync(bytes, cancellationToken));
                cms.RemoveCertificate(issuer.Certificate);
                var token = Decode(cms.Encode());
                var expected = new CmsTimestampCheck(CmsDigestAlgorithm.Sha256, CmsDigestStatus.Available, true, false);
                await Assert.That(CmsTimestamps.Verify(token, bytes, [], out var missing)).IsEqualTo(expected);
                await Assert.That(missing).IsNull();
                var released = X509CertificateLoader.LoadCertificate(issuer.Certificate.RawData);
                var extras = new X509Certificate2Collection(released);
                released.Dispose();
                await Assert.That(CmsTimestamps.Verify(token, bytes, extras, out var unavailable)).IsEqualTo(expected);
                await Assert.That(unavailable).IsNull();

                // A separately supplied authority can match the certificate digest but fail when the provider reads its key usages.
                using var damaged = X509CertificateLoader.LoadCertificate(issuer.Certificate.RawData);
                var usage = damaged.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single();
                usage.CopyFrom(new X509Extension(usage.Oid!, [], critical: true));
                await Assert.That(CmsTimestamps.Verify(token, bytes, [damaged], out var unusable)).IsEqualTo(expected);
                await Assert.That(unusable).IsNull();
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>Incomplete timestamp fields do not identify any message imprint algorithm.</summary>
    [Test]
    public void IncompleteImprintIsUnknown() =>
        Gen.Byte.Sample(static version =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteInteger(version);
                writer.WriteObjectIdentifier(UnknownOid);
                using (writer.PushSequence())
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier(CmsDigests.Sha256Oid);
                    }
                }
            }

            byte[][] incomplete = [[], [0x30, 0], [0x30, 0x03, 0x02, 1, version], [0x30, 0x05, 0x02, 1, version, 0x05, 0], [0x30, 0x07, 0x02, 1, version, 0x05, 0, 0x30, 0]];
            return Array.TrueForAll(incomplete, static data => CmsTimestamps.ImprintStatus(data, out var digest) == CmsDigestStatus.Unknown && digest == CmsDigestAlgorithm.Unknown)
                && CmsTimestamps.ImprintStatus(writer.Encode(), out var algorithm) == CmsDigestStatus.Available && algorithm == CmsDigestAlgorithm.Sha256;
        });

    /// <summary>Reads a token that identifies its authority by issuer and serial number, with the chosen signer digest.</summary>
    /// <param name="original">The original token, with a SHA-256 imprint and signer digest.</param>
    /// <param name="authority">The certificate to supply separately.</param>
    /// <param name="oid">The replacement digest identifier, with the same encoding length.</param>
    /// <param name="status">Whether the replacement identifier can be used.</param>
    /// <param name="algorithm">The replacement digest.</param>
    /// <returns>The token with an unchanged message imprint.</returns>
    /// <exception cref="InvalidDataException">The test authority did not produce a signer identifier of the expected length.</exception>
    private static Rfc3161TimestampToken WithoutEmbeddedCertificate(byte[] original, X509Certificate2 authority, string oid, out CmsDigestStatus status, out CmsDigestAlgorithm algorithm)
    {
        var cms = new SignedCms();
        cms.Decode(original);
        cms.RemoveCertificate(authority);
        var bytes = cms.Encode();
        if (!CmsSignerReader.TryRead(bytes, out var signer))
        {
            throw new InvalidDataException("No timestamp signer was found.");
        }

        var identifier = bytes.AsSpan(signer.DigestAlgorithm);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteObjectIdentifier(CmsDigests.Sha256Oid);
        var old = writer.Encode();
        var at = identifier.IndexOf(old);
        writer.Reset();
        writer.WriteObjectIdentifier(oid);
        if (at < 0 || writer.GetEncodedLength() != old.Length)
        {
            throw new InvalidDataException("The signer digest has an unexpected encoding.");
        }

        _ = writer.Encode(identifier[at..]);
        status = CmsDigests.ReadIdentifier(identifier, out algorithm);
        return Decode(bytes);
    }

    /// <summary>Decodes one complete token from the local authority.</summary>
    /// <param name="encoded">The signed token.</param>
    /// <returns>The RFC 3161 token.</returns>
    /// <exception cref="InvalidDataException">The authority returned an incomplete or invalid token.</exception>
    private static Rfc3161TimestampToken Decode(byte[] encoded) =>
        Rfc3161TimestampToken.TryDecode(encoded, out var token, out var length) && length == encoded.Length
            ? token
            : throw new InvalidDataException("The test authority did not produce one complete timestamp.");
}
