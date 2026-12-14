// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks CMS digest identifiers and hashes against the ASN.1 and cryptography libraries.</summary>
public sealed class CmsDigestsFuzzTests
{
    /// <summary>The output length required for id-shake256-len, in bits.</summary>
    private const int ShakeBits = 512;

    /// <summary>Each digest writes the same bytes as the platform hash for arbitrary messages.</summary>
    [Test]
    public void HashMatchesPlatform() =>
        Gen.Select(Gen.Enum<CmsDigestAlgorithm>(), FuzzInputs.Bytes).Sample(static (algorithm, data) =>
        {
            Span<byte> output = stackalloc byte[CmsDigests.MaxLength];
            var written = CmsDigests.Hash(algorithm, data, output);
            var name = CmsDigests.HashName(algorithm);
            var status = CmsDigests.Status(algorithm);
            var label = CmsDigests.Name(algorithm);
            if (status != CmsDigestStatus.Available)
            {
                return written == 0 && !string.IsNullOrEmpty(label);
            }

            var reference = algorithm == CmsDigestAlgorithm.Shake256
                ? Shake256.HashData(data, CmsDigests.MaxLength)
                : CryptographicOperations.HashData(name, data);
            return written == CmsDigests.Length(algorithm) && output[..written].SequenceEqual(reference);
        });

    /// <summary>An integer outside the defined algorithms has no identifier, name or digest output.</summary>
    [Test]
    public void UndefinedAlgorithmHasNoDigest() =>
        Gen.Int.Where(static value => !Enum.IsDefined((CmsDigestAlgorithm)value)).Sample(static value =>
        {
            var algorithm = (CmsDigestAlgorithm)value;
            Span<byte> output = stackalloc byte[CmsDigests.MaxLength];
            return CmsDigests.Status(algorithm) == CmsDigestStatus.Unknown
                && CmsDigests.Length(algorithm) == 0 && CmsDigests.EncodeOid(algorithm, output) == 0
                && CmsDigests.Oid(algorithm).Length == 0 && CmsDigests.HashName(algorithm) == default
                && CmsDigests.Name(algorithm) == "an unknown digest" && CmsDigests.Hash(algorithm, [], output) == 0;
        });

    /// <summary>The encoded OID and its dotted form identify the same digest.</summary>
    [Test]
    public void IdentifierEncodingsAgree() =>
        Gen.Select(Gen.Enum<CmsDigestAlgorithm>(), Gen.Bool).Sample(static (algorithm, supported) =>
        {
            var status = supported ? CmsDigestStatus.Available : CmsDigestStatus.NotAvailable;
            var oid = CmsDigests.Oid(algorithm);
            Span<byte> encoded = stackalloc byte[CmsDigests.MaxEncodedOidLength];
            var length = CmsDigests.EncodeOid(algorithm, encoded);
            if (CmsDigests.FromOid(oid) != algorithm || CmsDigests.Available(supported) != status)
            {
                return false;
            }

            if (length == 0)
            {
                return algorithm == CmsDigestAlgorithm.Unknown;
            }

            var writer = new AsnWriter(AsnEncodingRules.DER);
            writer.WriteObjectIdentifier(oid);
            return CmsDer.TryReadChild(writer.Encode(), Asn1Tag.ObjectIdentifier, out var contents)
                && encoded[..length].SequenceEqual(contents) && CmsDigests.FromEncoded(contents) == algorithm;
        });

    /// <summary>Named and unlisted OIDs retain their identity when read inside an algorithm identifier.</summary>
    [Test]
    public void IdentifierReadsObjectIdentifier() =>
        Gen.Select(Gen.Enum<CmsDigestAlgorithm>(), Gen.Int[0, int.MaxValue], Gen.Bool).Sample(static (digest, arc, alternate) =>
        {
            var oid = digest switch
            {
                CmsDigestAlgorithm.Unknown when alternate => string.Create(CultureInfo.InvariantCulture, $"2.16.840.1.101.3.4.2.{(long)byte.MaxValue + arc}"),
                CmsDigestAlgorithm.Unknown => string.Create(CultureInfo.InvariantCulture, $"1.3.6.1.4.1.{arc}"),
                CmsDigestAlgorithm.Shake128 when alternate => CmsDigests.Shake128LenOid,
                CmsDigestAlgorithm.Shake256 when alternate => CmsDigests.Shake256LenOid,
                _ => CmsDigests.Oid(digest),
            };
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(oid);
            }

            var encoding = writer.Encode();
            var expected = oid == CmsDigests.Shake256LenOid ? CmsDigestStatus.NotAllowed : CmsDigests.Status(digest);
            var shake = digest is CmsDigestAlgorithm.Shake128 or CmsDigestAlgorithm.Shake256;
            return CmsDigests.IsShake(oid) == shake && CmsDigests.FromOid(oid) == digest && CmsDigests.ReadIdentifier(encoding, out var actual) == expected
                && actual == digest && CmsDigests.IsFixedShake256(encoding) == (oid == CmsDigests.Shake256Oid);
        });

    /// <summary>Every short final arc of a NIST hash OID has the same mapping in binary and dotted form.</summary>
    [Test]
    public void NistHashArcsHaveOneMapping() =>
        Gen.Byte.Sample(static arc =>
        {
            var oid = string.Create(CultureInfo.InvariantCulture, $"2.16.840.1.101.3.4.2.{arc}");
            var writer = new AsnWriter(AsnEncodingRules.DER);
            writer.WriteObjectIdentifier(oid);
            return CmsDer.TryReadChild(writer.Encode(), Asn1Tag.ObjectIdentifier, out var encoded)
                && CmsDigests.FromEncoded(encoded) == CmsDigests.FromOid(oid);
        });

    /// <summary>A scalar, an empty sequence and a sequence starting with an octet string do not name a digest.</summary>
    [Test]
    public void NonIdentifiersHaveUnknownStatus() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, sequence, field) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            if (sequence)
            {
                using (writer.PushSequence())
                {
                    if (field)
                    {
                        writer.WriteOctetString(bytes);
                    }
                }
            }
            else
            {
                writer.WriteOctetString(bytes);
            }

            var encoded = writer.Encode();
            return CmsDigests.ReadIdentifier(encoded, out var digest) == CmsDigestStatus.Unknown && digest == CmsDigestAlgorithm.Unknown
                && !CmsDigests.IsFixedShake256(encoded);
        });

    /// <summary>An explicit SHAKE length larger than a signed 32-bit integer is not the required length.</summary>
    [Test]
    public void OversizedShakeLengthIsNotAllowed() =>
        Gen.UInt.Sample(static low =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(CmsDigests.Shake256LenOid);
                writer.WriteInteger((long)uint.MaxValue + low);
            }

            return CmsDigests.ReadIdentifier(writer.Encode(), out var digest) == CmsDigestStatus.NotAllowed && digest == CmsDigestAlgorithm.Shake256;
        });

    /// <summary>Only an absent fixed-length parameter or an explicit integer of 512 bits is legal for SHAKE256.</summary>
    [Test]
    public void ShakeParametersDetermineStatus() =>
        Gen.Select(Gen.Bool, Gen.OneOf(Gen.Int, Gen.Const(ShakeBits)), Gen.Bool, Gen.Bool).Sample(static (explicitLength, bits, include, extra) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(explicitLength ? CmsDigests.Shake256LenOid : CmsDigests.Shake256Oid);
                if (include)
                {
                    writer.WriteInteger(bits);
                }

                if (extra)
                {
                    writer.WriteNull();
                }
            }

            var bytes = writer.Encode();
            var fixedForm = !explicitLength && !include && !extra;
            var allowed = fixedForm || (explicitLength && include && bits == ShakeBits && !extra);
            var expected = allowed ? CmsDigests.Available(Shake256.IsSupported) : CmsDigestStatus.NotAllowed;
            return CmsDigests.ReadIdentifier(bytes, out var algorithm) == expected && algorithm == CmsDigestAlgorithm.Shake256
                && CmsDigests.IsFixedShake256(bytes) == fixedForm;
        });
}
