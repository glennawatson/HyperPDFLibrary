// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>
/// Builds a PDF MAC token from named parts, any of which a test can replace with other bytes. The content digest and the
/// MAC are computed over the parts as replaced, so a changed part is judged on its own and not as a broken digest.
/// </summary>
/// <param name="Replacements">The bytes to use instead of a part, by the part's name.</param>
internal sealed record MacTokenParts(Dictionary<string, byte[]> Replacements)
{
    /// <summary>The identifier octet of the constructed <c>[2]</c> attributes in the token.</summary>
    private const byte StoredAttributesTag = 0xA2;

    /// <summary>The context tag number of the digest algorithm.</summary>
    private const int DigestContext = 1;

    /// <summary>The context tag number of the MAC algorithm in the protection attribute.</summary>
    private const int MacContext = 2;

    /// <summary>The context tag number of the password recipient.</summary>
    private const int RecipientContext = 3;

    /// <summary>The length of a SHA-256 digest.</summary>
    private const int DigestLength = 32;

    /// <summary>Gets the digest of the document bytes the token holds unless replaced.</summary>
    internal static byte[] DataDigest { get; } = new byte[DigestLength];

    /// <summary>Encodes one attribute with one value set.</summary>
    /// <param name="oid">The attribute type.</param>
    /// <param name="value">The encoded values.</param>
    /// <returns>The attribute.</returns>
    internal static byte[] Attribute(string oid, params byte[][] value) => MacDer.Sequence(MacDer.Oid(oid), MacDer.SetOf(value));

    /// <summary>Builds the token.</summary>
    /// <param name="fileKey">The file encryption key.</param>
    /// <param name="salt">The 32-byte salt.</param>
    /// <returns>The DER token.</returns>
    internal byte[] Build(byte[] fileKey, byte[] salt)
    {
        var wrapped = MacToken.Wrap(MacToken.Hkdf(fileKey, salt, "PDFMAC"u8.ToArray(), MacToken.KeyLength), MacToken.MacKey);
        var content = Part("content", Content());
        var attributes = Attributes(content);
        var mac = HMACSHA256.HashData(MacToken.MacKey, attributes);
        var stored = attributes.ToArray();
        stored[0] = StoredAttributesTag;
        var authenticated = MacDer.Sequence(
            Part("version", MacDer.Integer(0)),
            Part("originator", []),
            Part("recipients", MacDer.SetOf(Recipient(wrapped))),
            Part("mac.algorithm", MacDer.Sequence(MacDer.Oid(MacToken.HmacSha256Oid), MacDer.Null())),
            Part("digest.algorithm", MacDer.Context(DigestContext, true, MacDer.Oid(MacToken.AlgorithmIdentifier(MacToken.Sha256)))),
            Encapsulated(content),
            Part(nameof(attributes), stored),
            Part(nameof(mac), MacDer.Octets(mac)),
            Part("authenticated.extra", []));
        return
        [
            .. MacDer.Sequence(Part("type", MacDer.Oid(MacToken.AuthDataOid)), MacDer.Context(0, true, authenticated)),
            .. Part("token.extra", []),
        ];
    }

    /// <summary>Gets a part, or its replacement.</summary>
    /// <param name="name">The part's name.</param>
    /// <param name="value">The part.</param>
    /// <returns>The bytes to write.</returns>
    private byte[] Part(string name, byte[] value) => Replacements.TryGetValue(name, out var replacement) ? replacement : value;

    /// <summary>Builds the PdfMacIntegrityInfo.</summary>
    /// <returns>The DER.</returns>
    private byte[] Content() =>
    [
        .. MacDer.Sequence(
            Part("info.version", MacDer.Integer(0)),
            Part("info.data", MacDer.Octets(DataDigest)),
            Part("info.signature", [])),
        .. Part("info.extra", []),
    ];

    /// <summary>Builds the authenticated attributes with a SET OF tag.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The DER.</returns>
    private byte[] Attributes(byte[] content)
    {
        var protection = MacDer.Sequence(
            Part("protection.digest", MacDer.Sequence(MacDer.Oid(MacToken.AlgorithmIdentifier(MacToken.Sha256)))),
            Part("protection.mac", MacDer.Context(MacContext, true, MacDer.Oid(MacToken.HmacSha256Oid), MacDer.Null())),
            Part("protection.extra", []));
        return MacDer.SetOf(
            Part("attribute.type", Attribute(MacToken.ContentTypeOid, MacDer.Oid(MacToken.IntegrityInfoOid))),
            Part("attribute.digest", Attribute(MacToken.MessageDigestOid, MacDer.Octets(MacToken.Hash(MacToken.Sha256, content)))),
            Part("attribute.protection", Attribute(MacToken.AlgorithmProtectionOid, protection)),
            Part("attribute.extra", []));
    }

    /// <summary>Builds the PasswordRecipientInfo.</summary>
    /// <param name="wrapped">The wrapped MAC key.</param>
    /// <returns>The DER.</returns>
    private byte[] Recipient(byte[] wrapped) =>
    [
        .. MacDer.Context(
            RecipientContext,
            true,
            Part("recipient.version", MacDer.Integer(0)),
            Part("recipient.derivation", MacDer.Context(0, true, MacDer.Oid(MacToken.WrapKdfOid))),
            Part("recipient.wrap", MacDer.Sequence(MacDer.Oid(MacToken.Aes256WrapOid))),
            Part("recipient.key", MacDer.Octets(wrapped)),
            Part("recipient.extra", [])),
        .. Part("recipients.extra", []),
    ];

    /// <summary>Builds the EncapsulatedContentInfo.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The DER.</returns>
    private byte[] Encapsulated(byte[] content) =>
        MacDer.Sequence(
            Part("encapsulated.type", MacDer.Oid(MacToken.IntegrityInfoOid)),
            MacDer.Context(0, true, MacDer.Octets(content), Part("wrapper.extra", [])),
            Part("encapsulated.extra", []));
}
