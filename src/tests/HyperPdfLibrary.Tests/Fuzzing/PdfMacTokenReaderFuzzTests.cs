// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the PDF MAC token reader reports each defect of ISO/TS 32004 6.3 with its own status.</summary>
public sealed class PdfMacTokenReaderFuzzTests
{
    /// <summary>The token part named recipient.key.</summary>
    private const string RecipientKey = "recipient.key";

    /// <summary>The token part named mac.algorithm.</summary>
    private const string MacAlgorithm = "mac.algorithm";

    /// <summary>The token part named digest.algorithm.</summary>
    private const string DigestAlgorithm = "digest.algorithm";

    /// <summary>The token part named attribute.type.</summary>
    private const string AttributeType = "attribute.type";

    /// <summary>The token part named attribute.digest.</summary>
    private const string AttributeDigest = "attribute.digest";

    /// <summary>The token part named attribute.protection.</summary>
    private const string AttributeProtection = "attribute.protection";

    /// <summary>The token part named protection.mac.</summary>
    private const string ProtectionMac = "protection.mac";

    /// <summary>The token part named version.</summary>
    private const string VersionPart = "version";

    /// <summary>The token part named info.signature.</summary>
    private const string InfoSignature = "info.signature";

    /// <summary>The number of key and salt pairs sampled.</summary>
    private const int Samples = 4;

    /// <summary>The length of the file key and of the salt.</summary>
    private const int KeyLength = 32;

    /// <summary>The length of a SHA-256 digest.</summary>
    private const int DigestLength = 32;

    /// <summary>A wrapped key below the fewest bytes allowed.</summary>
    private const int ShortKey = 16;

    /// <summary>A wrapped key above the most bytes allowed.</summary>
    private const int LongKey = 80;

    /// <summary>A wrapped key that is not whole 8-byte blocks.</summary>
    private const int UnevenKey = 33;

    /// <summary>The context tag number of the MAC algorithm in the protection attribute.</summary>
    private const int MacProtectionTag = 2;

    /// <summary>An object identifier nothing uses.</summary>
    private const string OtherOid = "1.2.3";

    /// <summary>An INTEGER of two bytes.</summary>
    private static readonly byte[] LongZero = [2, 2, 1, 0];

    /// <summary>Gets an ASN.1 NULL, used as a value that does not belong.</summary>
    private static byte[] Stray => MacDer.Null();

    /// <summary>Every defect of the token is reported as its status.</summary>
    [Test]
    public void ReportsEveryDefect() =>
        Gen.Select(Gen.Byte.Array[KeyLength], Gen.Byte.Array[KeyLength]).Sample(
            static (fileKey, salt) =>
            {
                foreach (var (name, replacement, expected) in Cases())
                {
                    var token = new MacTokenParts(new() { [name] = replacement }).Build(fileKey, salt);
                    var status = PdfMacTokenReader.Verify(token, fileKey, salt).Status;
                    if (status != expected)
                    {
                        throw new InvalidOperationException($"{name} {Convert.ToHexString(replacement)} gave {status}, expected {expected}");
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>Every version field must be a single zero byte.</summary>
    [Test]
    public void RefusesOtherVersions() =>
        Gen.Select(Gen.Byte.Array[KeyLength], Gen.Byte.Array[KeyLength], Gen.Byte[1, byte.MaxValue]).Sample(
            static (fileKey, salt, version) =>
            {
                byte[][] versions = [MacDer.Integer(version), [.. LongZero]];
                string[] parts = [VersionPart, "recipient.version", "info.version"];
                return Array.TrueForAll(
                    parts,
                    part => Array.TrueForAll(
                        versions,
                        value => PdfMacTokenReader.Verify(new MacTokenParts(new() { [part] = value }).Build(fileKey, salt), fileKey, salt).Status != PdfMacTokenStatus.Valid));
            },
            iter: Samples);

    /// <summary>A whole token is valid for its own key and salt only, and damaged or oversized bytes are reported.</summary>
    [Test]
    public void ReportsDamagedAndForeignTokens() =>
        Gen.Select(Gen.Byte.Array[KeyLength], Gen.Byte.Array[KeyLength], Gen.Int[1, KeyLength]).Sample(
            static (fileKey, salt, cut) =>
            {
                var token = new MacTokenParts([]).Build(fileKey, salt);
                var other = fileKey.ToArray();
                other[0] ^= byte.MaxValue;
                var valid = PdfMacTokenReader.Verify(token, fileKey, salt);
                return valid.Status == PdfMacTokenStatus.Valid && !valid.HasSignatureDigest
                    && PdfMacTokenReader.Verify(token, other, salt).Status == PdfMacTokenStatus.KeyUnwrapFailed
                    && PdfMacTokenReader.Verify(token.AsSpan(0, token.Length - cut), fileKey, salt).Status == PdfMacTokenStatus.Malformed
                    && PdfMacTokenReader.Verify([], fileKey, salt).Status == PdfMacTokenStatus.Malformed
                    && PdfMacTokenReader.Verify(new byte[PdfLimits.MaxMacTokenLength + 1], fileKey, salt).Status == PdfMacTokenStatus.Malformed
                    && PdfMacTokenReader.Verify(token, fileKey, salt.AsSpan(1)).Status == PdfMacTokenStatus.Malformed;
            },
            iter: Samples);

    /// <summary>Random bytes never throw and are never valid.</summary>
    [Test]
    public void RandomBytesAreNeverValid() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte.Array[KeyLength], Gen.Byte.Array[KeyLength]).Sample(
            static (token, fileKey, salt) => PdfMacTokenReader.Verify(token, fileKey, salt).Status != PdfMacTokenStatus.Valid);

    /// <summary>A digest this computer does not provide is told apart from one it does.</summary>
    [Test]
    public void MapsDigestAvailability() =>
        Gen.Enum<CmsDigestStatus>().Sample(static status =>
            (PdfMacTokenReader.Availability(status) == PdfMacTokenStatus.Valid) == (status == CmsDigestStatus.Available));

    /// <summary>Lists each replaced part and the status it gives.</summary>
    /// <returns>The cases.</returns>
    private static IEnumerable<MacTokenCase> Cases()
    {
        MacTokenCase[][] groups = [StructureCases(), RecipientCases(), AlgorithmCases(), AttributeCases(), ContentCases()];
        return groups.SelectMany(static group => group);
    }

    /// <summary>Lists the defects of the outer structure.</summary>
    /// <returns>The cases.</returns>
    private static MacTokenCase[] StructureCases() =>
    [
        new("type", MacDer.Oid("1.2.840.113549.1.7.1"), PdfMacTokenStatus.Malformed),
        new("token.extra", Stray, PdfMacTokenStatus.Malformed),
        new(VersionPart, MacDer.Integer(1), PdfMacTokenStatus.Malformed),
        new(VersionPart, [MacDer.IntegerTag, 1], PdfMacTokenStatus.Malformed),
        new("originator", MacDer.Context(0, true, Stray), PdfMacTokenStatus.Malformed),
        new("encapsulated.type", MacDer.Oid(OtherOid), PdfMacTokenStatus.Malformed),
        new("wrapper.extra", Stray, PdfMacTokenStatus.Malformed),
        new("encapsulated.extra", Stray, PdfMacTokenStatus.Malformed),
        new("attributes", Stray, PdfMacTokenStatus.Malformed),
        new("mac", MacDer.Octets(new byte[DigestLength]), PdfMacTokenStatus.MacMismatch),
        new("authenticated.extra", Stray, PdfMacTokenStatus.Malformed),
    ];

    /// <summary>Lists the defects of the password recipient.</summary>
    /// <returns>The cases.</returns>
    private static MacTokenCase[] RecipientCases() =>
    [
        new("recipients.extra", Stray, PdfMacTokenStatus.Malformed),
        new("recipient.version", MacDer.Integer(1), PdfMacTokenStatus.Malformed),
        new("recipient.extra", Stray, PdfMacTokenStatus.Malformed),
        new(RecipientKey, MacDer.Octets(new byte[ShortKey]), PdfMacTokenStatus.Malformed),
        new(RecipientKey, MacDer.Octets(new byte[LongKey]), PdfMacTokenStatus.Malformed),
        new(RecipientKey, MacDer.Octets(new byte[UnevenKey]), PdfMacTokenStatus.Malformed),
        new("recipient.derivation", MacDer.Context(0, true, MacDer.Oid(OtherOid)), PdfMacTokenStatus.UnsupportedAlgorithm),
        new("recipient.derivation", MacDer.Context(0, true, MacDer.Oid(MacToken.WrapKdfOid), Stray), PdfMacTokenStatus.UnsupportedAlgorithm),
        new("recipient.wrap", MacDer.Sequence(MacDer.Oid(OtherOid)), PdfMacTokenStatus.UnsupportedAlgorithm),
        new("recipient.wrap", MacDer.Sequence(MacDer.Oid(MacToken.Aes256WrapOid), Stray), PdfMacTokenStatus.UnsupportedAlgorithm),
    ];

    /// <summary>Lists the defects of the MAC and digest algorithms.</summary>
    /// <returns>The cases.</returns>
    private static MacTokenCase[] AlgorithmCases()
    {
        var digest = MacDer.Oid(MacToken.AlgorithmIdentifier(MacToken.Sha256));
        return
        [
            new(MacAlgorithm, MacDer.Sequence(MacDer.Oid(OtherOid)), PdfMacTokenStatus.UnsupportedAlgorithm),
            new(MacAlgorithm, MacDer.Sequence(MacDer.Oid(MacToken.HmacSha256Oid), MacDer.Integer(0)), PdfMacTokenStatus.UnsupportedAlgorithm),
            new(MacAlgorithm, MacDer.Sequence(MacDer.Oid(MacToken.HmacSha256Oid)), PdfMacTokenStatus.Valid),
            new(DigestAlgorithm, MacDer.Context(1, true, digest, MacDer.Integer(0)), PdfMacTokenStatus.Malformed),
            new(DigestAlgorithm, MacDer.Context(1, true, digest, Stray), PdfMacTokenStatus.Valid),
            new(DigestAlgorithm, MacDer.Context(1, true, MacDer.Oid("1.3.14.3.2.26")), PdfMacTokenStatus.DigestNotAllowed),
            new(DigestAlgorithm, MacDer.Context(1, true, MacDer.Oid(OtherOid)), PdfMacTokenStatus.DigestNotAllowed),
        ];
    }

    /// <summary>Lists the defects of the authenticated attributes.</summary>
    /// <returns>The cases.</returns>
    private static MacTokenCase[] AttributeCases()
    {
        var type = MacDer.Oid(MacToken.IntegrityInfoOid);
        var typed = MacTokenParts.Attribute(MacToken.ContentTypeOid, type);
        var digest = MacTokenParts.Attribute(MacToken.MessageDigestOid, MacDer.Octets(new byte[DigestLength]));
        var protection = MacDer.Sequence(MacDer.Sequence(MacDer.Oid(MacToken.AlgorithmIdentifier(MacToken.Sha256))));
        var protect = MacTokenParts.Attribute(MacToken.AlgorithmProtectionOid, protection);
        return
        [
            new(AttributeType, [], PdfMacTokenStatus.Malformed),
            new(AttributeType, MacTokenParts.Attribute(MacToken.ContentTypeOid, MacDer.Oid(OtherOid)), PdfMacTokenStatus.Malformed),
            new(AttributeType, MacTokenParts.Attribute(MacToken.ContentTypeOid, type, type), PdfMacTokenStatus.Malformed),
            new(AttributeType, [.. typed, .. typed], PdfMacTokenStatus.Malformed),
            new(AttributeDigest, [], PdfMacTokenStatus.Malformed),
            new(AttributeDigest, digest, PdfMacTokenStatus.ContentDigestMismatch),
            new(AttributeDigest, [.. digest, .. digest], PdfMacTokenStatus.Malformed),
            new(AttributeDigest, MacTokenParts.Attribute(MacToken.MessageDigestOid, MacDer.Octets([]), Stray), PdfMacTokenStatus.Malformed),
            new(AttributeProtection, [], PdfMacTokenStatus.Valid),
            new(AttributeProtection, [.. protect, .. protect], PdfMacTokenStatus.Malformed),
            new(AttributeProtection, MacTokenParts.Attribute(MacToken.AlgorithmProtectionOid, protection, Stray), PdfMacTokenStatus.Malformed),
            new("attribute.extra", MacTokenParts.Attribute(OtherOid, Stray), PdfMacTokenStatus.Valid),
            new("attribute.extra", MacDer.Sequence(MacDer.Oid(OtherOid), MacDer.SetOf(), Stray), PdfMacTokenStatus.Malformed),
            new("protection.digest", MacDer.Sequence(MacDer.Oid(MacToken.AlgorithmIdentifier("SHA-384"))), PdfMacTokenStatus.Malformed),
            new(ProtectionMac, [], PdfMacTokenStatus.Malformed),
            new(ProtectionMac, MacDer.Context(MacProtectionTag, true, MacDer.Oid(OtherOid)), PdfMacTokenStatus.Malformed),
            new(ProtectionMac, MacDer.Context(MacProtectionTag, true, MacDer.Oid(MacToken.HmacSha256Oid), MacDer.Integer(0)), PdfMacTokenStatus.Malformed),
            new("protection.extra", Stray, PdfMacTokenStatus.Malformed),
        ];
    }

    /// <summary>Lists the defects of the integrity information.</summary>
    /// <returns>The cases.</returns>
    private static MacTokenCase[] ContentCases()
    {
        var signature = MacDer.Context(0, false, new byte[DigestLength]);
        return
        [
            new("info.extra", Stray, PdfMacTokenStatus.Malformed),
            new("info.version", MacDer.Integer(1), PdfMacTokenStatus.Malformed),
            new("info.data", MacDer.Octets(new byte[DigestLength - 1]), PdfMacTokenStatus.Malformed),
            new(InfoSignature, signature, PdfMacTokenStatus.Valid),
            new(InfoSignature, MacDer.Context(0, false), PdfMacTokenStatus.Valid),
            new(InfoSignature, MacDer.Context(0, false, new byte[DigestLength - 1]), PdfMacTokenStatus.Malformed),
            new(InfoSignature, [.. signature, .. Stray], PdfMacTokenStatus.Malformed),
        ];
    }
}
