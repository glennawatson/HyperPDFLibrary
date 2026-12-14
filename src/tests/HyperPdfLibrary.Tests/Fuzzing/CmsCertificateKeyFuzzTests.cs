// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the subject key reader preserves the algorithm, optional parameters and public bits.</summary>
public sealed class CmsCertificateKeyFuzzTests
{
    /// <summary>The generic EC public-key identifier.</summary>
    private const string Ec = "1.2.840.10045.2.1";

    /// <summary>The Ed25519 identifier.</summary>
    private const string Ed25519 = "1.3.101.112";

    /// <summary>The Ed448 identifier.</summary>
    private const string Ed448 = "1.3.101.113";

    /// <summary>Version and optional algorithm parameters do not change the bytes returned for a key.</summary>
    [Test]
    public void EncodedPublicKeyPreservesFields() =>
        Gen.Select(Gen.OneOf(Ec, Ed25519, Ed448, "1.2.3"), FuzzInputs.Bytes, Gen.Bool, Gen.Bool)
            .Sample(static (oid, bits, version, parameters) =>
            {
                var writer = new AsnWriter(AsnEncodingRules.DER);
                using (writer.PushSequence())
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier(oid);
                        if (parameters)
                        {
                            writer.WriteNull();
                        }
                    }

                    writer.WriteBitString(bits);
                }

                var cert = CmsCertificateKeyTests.Certificate(version, CmsCertificateKeyTests.FieldsBeforeKey, writer.Encode());
                var key = CmsCertificateKey.Read(cert);
                return key.PublicKey.SequenceEqual(bits) && key.IsEllipticCurve == (oid == Ec)
                    && key.IsEd25519 == (oid == Ed25519) && key.IsEd448 == (oid == Ed448) && key.IsEdwards == (oid is Ed25519 or Ed448)
                    && key.Parameters.SequenceEqual(parameters ? [0x05, 0x00] : ReadOnlySpan<byte>.Empty);
            });

    /// <summary>Truncated input never fabricates an algorithm or a public key.</summary>
    [Test]
    public void IncompleteContainersHaveNoKey() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Int[0, int.MaxValue], Gen.Bool).Sample(static (bytes, position, version) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            writer.WriteOctetString(bytes);
            var cert = CmsCertificateKeyTests.Certificate(version, CmsCertificateKeyTests.FieldsBeforeKey, writer.Encode());
            var key = CmsCertificateKey.Read(cert.AsSpan(0, position % cert.Length));
            return key.Algorithm.IsEmpty && key.Parameters.IsEmpty && key.PublicKey.IsEmpty;
        });

    /// <summary>Removing fields before or within SubjectPublicKeyInfo prevents the reader from reporting any key.</summary>
    [Test]
    public void MissingKeyFieldsHaveNoAlgorithm() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Int[0, CmsCertificateKeyTests.FieldsBeforeKey]).Sample(static (bits, version, fields) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                {
                    // An AlgorithmIdentifier must start with an OID.
                }

                writer.WriteBitString(bits);
            }

            var emptyIdentifier = CmsCertificateKeyTests.Certificate(version, fields, writer.Encode());
            var noKey = CmsCertificateKeyTests.Certificate(version, fields, null);
            return CmsCertificateKey.Read(emptyIdentifier).Algorithm.IsEmpty && CmsCertificateKey.Read(noKey).Algorithm.IsEmpty;
        });

    /// <summary>A key needs both an algorithm and a BIT STRING that includes an unused-bits count.</summary>
    [Test]
    public void MissingKeyBitsHaveNoAlgorithm() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf(string.Empty, "0500", "0300")).Sample(static (version, identifier, tail) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                if (identifier)
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier(Ec);
                    }
                }

                if (tail.Length != 0)
                {
                    writer.WriteEncodedValue(Convert.FromHexString(tail));
                }
            }

            var cert = CmsCertificateKeyTests.Certificate(version, CmsCertificateKeyTests.FieldsBeforeKey, writer.Encode());
            return CmsCertificateKey.Read(cert).Algorithm.IsEmpty;
        });

    /// <summary>The platform certificate and the raw DER reader agree with the platform's public key.</summary>
    /// <remarks>Only the Windows chain engine rejects Edwards keys before chain building. The Windows run checks that branch.</remarks>
    [Test]
    public void PlatformCertificateReturnsSameKey() =>
        Gen.OneOf("p256.crt", "p384.crt", "p521.crt", "ed25519.crt", "ed448.crt").Sample(static name =>
        {
            using var cert = EcSignatures.Certificate(name);
            var key = CmsCertificateKey.Read(cert);
            var other = CmsCertificateKey.Read(cert.RawDataMemory.Span);
            var publicKey = cert.PublicKey;
            return key.Algorithm.SequenceEqual(other.Algorithm) && key.PublicKey.SequenceEqual(publicKey.EncodedKeyValue.RawData)
                && key.Parameters.SequenceEqual(publicKey.EncodedParameters?.RawData)
                && CmsChainSupport.CanBuild(cert, true) == !key.IsEdwards && CmsChainSupport.CanBuild(cert, false)
                && CmsChainSupport.CanBuild(cert) == (!OperatingSystem.IsWindows() || !key.IsEdwards);
        });
}
