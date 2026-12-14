// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Signatures;

/// <summary>Tests for reading a signer's signature AlgorithmIdentifier into its kind and digest.</summary>
public sealed class CmsSignatureAlgorithmsTests
{
    /// <summary>The Edwards curve OIDs of RFC 8410 read as Ed25519 and Ed448 with no digest.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EdwardsAlgorithmsReadWithNoDigest()
    {
        CmsSignatureAlgorithm ed25519 = new(CmsSignatureKind.Ed25519, CmsDigestAlgorithm.Unknown);
        CmsSignatureAlgorithm ed448 = new(CmsSignatureKind.Ed448, CmsDigestAlgorithm.Unknown);
        await Assert.That(Read("1.3.101.112")).IsEqualTo(ed25519);
        await Assert.That(Read("1.3.101.113")).IsEqualTo(ed448);
    }

    /// <summary>The ecdsa-with-SHA1 OID and the ecdsa-with-SHA2 family of RFC 5758 read with their digests.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EcdsaWithSha1AndSha2ReadTheirDigests()
    {
        await Assert.That(Read("1.2.840.10045.4.1")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Sha1));
        await Assert.That(Read("1.2.840.10045.4.3.2")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Sha256));
        await Assert.That(Read("1.2.840.10045.4.3.3")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Sha384));
        await Assert.That(Read("1.2.840.10045.4.3.4")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Sha512));
    }

    /// <summary>The ecdsa-with-SHA3 OIDs of NIST and id-ecdsa-with-shake256 of RFC 8692 read with their digests.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EcdsaWithSha3AndShake256ReadTheirDigests()
    {
        await Assert.That(Read("2.16.840.1.101.3.4.3.10")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Sha3_256));
        await Assert.That(Read("2.16.840.1.101.3.4.3.11")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Sha3_384));
        await Assert.That(Read("2.16.840.1.101.3.4.3.12")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Sha3_512));
        await Assert.That(Read("1.3.6.1.5.5.7.6.33")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Shake256));
    }

    /// <summary>The id-ecPublicKey OID, which some writers give as the signature algorithm, reads as ECDSA with no digest of its own.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EcPublicKeyReadsAsEcdsaWithNoDigest() =>
        await Assert.That(Read("1.2.840.10045.2.1")).IsEqualTo(Ecdsa(CmsDigestAlgorithm.Unknown));

    /// <summary>Other OIDs, unknown arcs under the ECDSA branches and identifiers that are not a SEQUENCE read as no algorithm.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OtherIdentifiersReadAsNoAlgorithm()
    {
        await Assert.That(Read("1.2.840.113549.1.1.11")).IsEqualTo(default(CmsSignatureAlgorithm));
        await Assert.That(Read("1.2.840.10045.4.2")).IsEqualTo(default(CmsSignatureAlgorithm));
        await Assert.That(Read("1.2.840.10045.4.3.9")).IsEqualTo(default(CmsSignatureAlgorithm));
        await Assert.That(Read("2.16.840.1.101.3.4.3.13")).IsEqualTo(default(CmsSignatureAlgorithm));
        await Assert.That(Read("2.16.840.1.101.3.4.2.10")).IsEqualTo(default(CmsSignatureAlgorithm));
        await Assert.That(CmsSignatureAlgorithms.Read(Null())).IsEqualTo(default(CmsSignatureAlgorithm));
        await Assert.That(CmsSignatureAlgorithms.Read(SequenceOfNull())).IsEqualTo(default(CmsSignatureAlgorithm));
    }

    /// <summary>Makes the ECDSA reading for a digest.</summary>
    /// <param name="digest">The digest.</param>
    /// <returns>The reading.</returns>
    private static CmsSignatureAlgorithm Ecdsa(CmsDigestAlgorithm digest) => new(CmsSignatureKind.Ecdsa, digest);

    /// <summary>Reads an AlgorithmIdentifier that holds only an OID.</summary>
    /// <param name="oid">The OID in dotted form.</param>
    /// <returns>The reading.</returns>
    private static CmsSignatureAlgorithm Read(string oid)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
        }

        return CmsSignatureAlgorithms.Read(writer.Encode());
    }

    /// <summary>Encodes a bare NULL, which is not a SEQUENCE.</summary>
    /// <returns>The encoding.</returns>
    private static byte[] Null()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteNull();
        return writer.Encode();
    }

    /// <summary>Encodes a SEQUENCE whose first element is a NULL instead of an OID.</summary>
    /// <returns>The encoding.</returns>
    private static byte[] SequenceOfNull()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteNull();
        }

        return writer.Encode();
    }
}
