// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Signatures;

/// <summary>Tests for reading the subject public key of a certificate from its DER bytes.</summary>
public sealed class CmsCertificateKeyTests
{
    /// <summary>The fields of a TBSCertificate before its key, after the optional version: serial, signature, issuer, validity and subject.</summary>
    internal const int FieldsBeforeKey = 5;

    /// <summary>The encoded version of an X.509 v3 certificate.</summary>
    private const int Version3 = 2;

    /// <summary>The id-ecPublicKey OID.</summary>
    private const string EcPublicKey = "1.2.840.10045.2.1";

    /// <summary>The prime256v1 curve OID, given as an EC key's parameters.</summary>
    private const string Prime256v1 = "1.2.840.10045.3.1.7";

    /// <summary>The id-Ed25519 OID.</summary>
    private const string Ed25519 = "1.3.101.112";

    /// <summary>The id-Ed448 OID.</summary>
    private const string Ed448 = "1.3.101.113";

    /// <summary>The key bits used by every test key.</summary>
    private static readonly byte[] KeyBits = [0x04, 0x01, 0x02];

    /// <summary>An elliptic-curve key with named-curve parameters reads its algorithm, parameters and key bits.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EllipticCurveKeyReadsWithItsParameters()
    {
        var facts = Facts(Certificate(true, FieldsBeforeKey, KeyInfo(EcPublicKey, true)));

        await Assert.That(facts.IsEllipticCurve).IsTrue();
        await Assert.That(facts.IsEdwards).IsFalse();
        await Assert.That(facts.Parameters).IsEqualTo(Convert.ToHexString(Oid(Prime256v1)));
        await Assert.That(facts.PublicKey).IsEqualTo(Convert.ToHexString(KeyBits));
    }

    /// <summary>Edwards keys have no parameters and are told apart by their OIDs.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EdwardsKeysReadWithoutParameters()
    {
        var ed25519 = Facts(Certificate(true, FieldsBeforeKey, KeyInfo(Ed25519, false)));
        var ed448 = Facts(Certificate(true, FieldsBeforeKey, KeyInfo(Ed448, false)));

        await Assert.That(ed25519.IsEd25519).IsTrue();
        await Assert.That(ed25519.IsEdwards).IsTrue();
        await Assert.That(ed25519.Parameters).IsEmpty();
        await Assert.That(ed448.IsEd448).IsTrue();
        await Assert.That(ed448.IsEd25519).IsFalse();
        await Assert.That(ed448.IsEdwards).IsTrue();
    }

    /// <summary>
    /// The version is optional: a certificate without it, or whose first field has another context-specific tag, starts with
    /// the serial number, so one field fewer comes before the key.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task KeyIsFoundWithoutAVersion()
    {
        await Assert.That(Facts(Certificate(false, FieldsBeforeKey, KeyInfo(Ed25519, false))).IsEd25519).IsTrue();
        Asn1Tag otherContextTag = new(TagClass.ContextSpecific, 1);
        await Assert.That(Facts(CertificateStartingWithTag(otherContextTag, KeyInfo(Ed25519, false))).IsEd25519).IsTrue();
    }

    /// <summary>DER that is cut short or holds too few fields gives a key with no algorithm.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DamagedCertificatesGiveNoKey()
    {
        await Assert.That(Facts([]).Algorithm).IsEmpty();
        await Assert.That(Facts(Sequence([])).Algorithm).IsEmpty();
        await Assert.That(Facts(Sequence(Sequence([]))).Algorithm).IsEmpty();
        await Assert.That(Facts(Certificate(true, FieldsBeforeKey - 1, null)).Algorithm).IsEmpty();
        await Assert.That(Facts(Certificate(true, FieldsBeforeKey, null)).Algorithm).IsEmpty();
    }

    /// <summary>A key whose SubjectPublicKeyInfo has no identifier, no key bits or an empty identifier gives no key.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DamagedKeyInfoGivesNoKey()
    {
        await Assert.That(Facts(Certificate(true, FieldsBeforeKey, Sequence([]))).Algorithm).IsEmpty();
        await Assert.That(Facts(Certificate(true, FieldsBeforeKey, Sequence(Sequence(Oid(Ed25519))))).Algorithm).IsEmpty();
        await Assert.That(Facts(Certificate(true, FieldsBeforeKey, Sequence([.. Sequence(Oid(Ed25519)), .. EmptyBitString()]))).Algorithm).IsEmpty();
        await Assert.That(Facts(Certificate(true, FieldsBeforeKey, Sequence([.. Sequence([]), .. BitString()]))).Algorithm).IsEmpty();
    }

    /// <summary>Encodes a certificate whose fields before the key are NULLs.</summary>
    /// <param name="withVersion">Whether the TBSCertificate starts with a version.</param>
    /// <param name="fields">The fields written after the version and before the key.</param>
    /// <param name="keyInfo">The encoded SubjectPublicKeyInfo, or <see langword="null"/> to leave it out.</param>
    /// <returns>The DER bytes.</returns>
    internal static byte[] Certificate(bool withVersion, int fields, byte[]? keyInfo)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                if (withVersion)
                {
                    using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
                    {
                        writer.WriteInteger(Version3);
                    }
                }

                for (var i = 0; i < fields; i++)
                {
                    writer.WriteNull();
                }

                if (keyInfo is not null)
                {
                    writer.WriteEncodedValue(keyInfo);
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>Reads a key and copies what the tests check out of it.</summary>
    /// <param name="der">The certificate's DER bytes.</param>
    /// <returns>The facts.</returns>
    private static KeyFacts Facts(byte[] der)
    {
        var key = CmsCertificateKey.Read(der);
        return new(
            Convert.ToHexString(key.Algorithm),
            Convert.ToHexString(key.Parameters),
            Convert.ToHexString(key.PublicKey),
            key.IsEllipticCurve,
            key.IsEd25519,
            key.IsEd448,
            key.IsEdwards);
    }

    /// <summary>Encodes a certificate whose first field has a given tag, followed by the fields before the key and the key.</summary>
    /// <param name="first">The first field's tag.</param>
    /// <param name="keyInfo">The encoded SubjectPublicKeyInfo.</param>
    /// <returns>The DER bytes.</returns>
    private static byte[] CertificateStartingWithTag(Asn1Tag first, byte[] keyInfo)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteNull(first);
                for (var i = 1; i < FieldsBeforeKey; i++)
                {
                    writer.WriteNull();
                }

                writer.WriteEncodedValue(keyInfo);
            }
        }

        return writer.Encode();
    }

    /// <summary>Encodes a SubjectPublicKeyInfo.</summary>
    /// <param name="algorithm">The key algorithm OID.</param>
    /// <param name="withParameters">Whether the identifier names the prime256v1 curve as its parameters.</param>
    /// <returns>The DER bytes.</returns>
    private static byte[] KeyInfo(string algorithm, bool withParameters)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(algorithm);
                if (withParameters)
                {
                    writer.WriteObjectIdentifier(Prime256v1);
                }
            }

            writer.WriteBitString(KeyBits);
        }

        return writer.Encode();
    }

    /// <summary>Encodes an OID.</summary>
    /// <param name="oid">The OID in dotted form.</param>
    /// <returns>The DER bytes.</returns>
    private static byte[] Oid(string oid)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteObjectIdentifier(oid);
        return writer.Encode();
    }

    /// <summary>Encodes a BIT STRING holding the test key bits.</summary>
    /// <returns>The DER bytes.</returns>
    private static byte[] BitString()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteBitString(KeyBits);
        return writer.Encode();
    }

    /// <summary>Gets a BIT STRING with no content at all, not even the unused-bits count.</summary>
    /// <returns>The bytes.</returns>
    private static byte[] EmptyBitString() => [(byte)UniversalTagNumber.BitString, 0];

    /// <summary>Encodes a SEQUENCE around some encoded values.</summary>
    /// <param name="content">The encoded values.</param>
    /// <returns>The DER bytes.</returns>
    private static byte[] Sequence(byte[] content)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            ReadOnlySpan<byte> rest = content;
            while (!rest.IsEmpty)
            {
                _ = AsnDecoder.ReadEncodedValue(rest, AsnEncodingRules.BER, out _, out _, out var consumed);
                writer.WriteEncodedValue(rest[..consumed]);
                rest = rest[consumed..];
            }
        }

        return writer.Encode();
    }

    /// <summary>What the tests check about a key read from a certificate.</summary>
    /// <param name="Algorithm">The algorithm OID's content bytes, in hex.</param>
    /// <param name="Parameters">The encoded parameters, in hex.</param>
    /// <param name="PublicKey">The key bits after the unused-bits count, in hex.</param>
    /// <param name="IsEllipticCurve">Whether the key is an elliptic-curve key.</param>
    /// <param name="IsEd25519">Whether the key is an Ed25519 key.</param>
    /// <param name="IsEd448">Whether the key is an Ed448 key.</param>
    /// <param name="IsEdwards">Whether the key is an Edwards key.</param>
    private sealed record KeyFacts(string Algorithm, string Parameters, string PublicKey, bool IsEllipticCurve, bool IsEd25519, bool IsEd448, bool IsEdwards);
}
