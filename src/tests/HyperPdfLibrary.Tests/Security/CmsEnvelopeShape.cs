// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using HyperPdfLibrary.Compat;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>
/// The parts of a CMS EnvelopedData with one ECDH key agreement recipient (RFC 5652 6.2.2 and RFC 5753), each of which a
/// test can change. <see cref="Build(X509Certificate2, byte[])"/> writes it, deriving the key with the ANSI X9.63 KDF
/// the RFC describes.
/// </summary>
internal sealed record CmsEnvelopeShape
{
    /// <summary>The OID of standard ECDH with SHA-1.</summary>
    internal const string StandardSha1 = "1.3.133.16.840.63.0.2";

    /// <summary>The OID of AES-256 key wrap.</summary>
    internal const string Wrap256 = "2.16.840.1.101.3.4.1.45";

    /// <summary>The OID of AES-256-CBC.</summary>
    internal const string Cbc256 = "2.16.840.1.101.3.4.1.42";

    /// <summary>The key length of AES-128.</summary>
    internal const int Aes128 = 16;

    /// <summary>The key length of AES-192.</summary>
    internal const int Aes192 = 24;

    /// <summary>The key length of AES-256.</summary>
    internal const int Aes256 = 32;

    /// <summary>The length of an AES block.</summary>
    private const int Block = 16;

    /// <summary>The bytes of the KDF counter and of the SharedInfo key length.</summary>
    private const int CounterLength = 4;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The first byte of an uncompressed point.</summary>
    private const byte Uncompressed = 4;

    /// <summary>The version of an EnvelopedData with a key agreement recipient.</summary>
    private const int EnvelopeVersion = 2;

    /// <summary>The version of a KeyAgreeRecipientInfo.</summary>
    private const int AgreementVersion = 3;

    /// <summary>The version of a KEKRecipientInfo.</summary>
    private const int KekVersion = 4;

    /// <summary>The tag of the SharedInfo's key length and of a KEK recipient.</summary>
    private const int SecondTag = 2;

    /// <summary>The tag of a password recipient.</summary>
    private const int PasswordTag = 3;

    /// <summary>Gets the OID of the key agreement scheme.</summary>
    internal string Scheme { get; init; } = StandardSha1;

    /// <summary>Gets the hash of the scheme's KDF.</summary>
    internal HashAlgorithmName Hash { get; init; } = HashAlgorithmName.SHA1;

    /// <summary>Gets the OID of the key wrap, or <see langword="null"/> to leave the wrap algorithm out.</summary>
    internal string? Wrap { get; init; } = Wrap256;

    /// <summary>Gets the key-encryption key length of the wrap.</summary>
    internal int WrapLength { get; init; } = Aes256;

    /// <summary>Gets a value indicating whether a stray value follows the wrap algorithm.</summary>
    internal bool StrayAfterWrap { get; init; }

    /// <summary>Gets the OID of the content cipher.</summary>
    internal string Cipher { get; init; } = Cbc256;

    /// <summary>Gets the content encryption key length.</summary>
    internal int ContentKeyLength { get; init; } = Aes256;

    /// <summary>Gets the user keying material, or <see langword="null"/> for none.</summary>
    internal byte[]? Ukm { get; init; }

    /// <summary>Gets how the recipient names the certificate.</summary>
    internal CmsRecipientName Name { get; init; }

    /// <summary>Gets a value indicating whether a recipient encrypted key for someone else comes first.</summary>
    internal bool OtherKeyFirst { get; init; }

    /// <summary>Gets how the originator is written.</summary>
    internal CmsOriginatorShape Originator { get; init; }

    /// <summary>Gets how the originator's point is changed.</summary>
    internal Func<byte[], byte[]>? Point { get; init; }

    /// <summary>Gets how the wrapped key is changed.</summary>
    internal Func<byte[], byte[]>? Wrapped { get; init; }

    /// <summary>Gets how the content is written.</summary>
    internal CmsContentShape Content { get; init; }

    /// <summary>Gets a value indicating whether the originatorInfo field is present.</summary>
    internal bool OriginatorInfo { get; init; }

    /// <summary>Gets the content type OID of the ContentInfo.</summary>
    internal string ContentType { get; init; } = "1.2.840.113549.1.7.3";

    /// <summary>Gets a value indicating whether recipients of other kinds come before the key agreement recipient.</summary>
    internal bool OtherKinds { get; init; }

    /// <summary>Writes the envelope for a certificate.</summary>
    /// <param name="certificate">The recipient, with an elliptic curve public key.</param>
    /// <param name="plain">The content to protect, at least a block long.</param>
    /// <returns>The DER of the ContentInfo.</returns>
    internal byte[] Build(X509Certificate2 certificate, byte[] plain) => Build(certificate, certificate, plain);

    /// <summary>Writes an envelope that names one certificate and agrees the key with another.</summary>
    /// <param name="certificate">The certificate the recipient names.</param>
    /// <param name="agreement">The elliptic curve certificate the key is agreed with.</param>
    /// <param name="plain">The content to protect, at least a block long.</param>
    /// <returns>The DER of the ContentInfo.</returns>
    internal byte[] Build(X509Certificate2 certificate, X509Certificate2 agreement, byte[] plain)
    {
        var cek = RandomNumberGenerator.GetBytes(ContentKeyLength);
        using var recipient = agreement.GetECDiffieHellmanPublicKey()!;
        using var peer = recipient.PublicKey;
        using var ephemeral = ECDiffieHellman.Create(recipient.ExportParameters(false).Curve);
        var parameters = ephemeral.ExportParameters(false);
        byte[] point = [Uncompressed, .. parameters.Q.X!, .. parameters.Q.Y!];
        var wrapAlgorithm = WrapAlgorithm();
        var wrapped = Protect(ephemeral, peer, wrapAlgorithm, cek);
        var written = Point is null ? point : Point(point);
        var protectedKey = Wrapped is null ? wrapped : Wrapped(wrapped);

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(ContentType);
            using (writer.PushSequence(Context(0)))
            using (writer.PushSequence())
            {
                writer.WriteInteger(EnvelopeVersion);
                WriteOriginatorInfo(writer);
                using (writer.PushSetOf())
                {
                    WriteOtherKinds(writer);
                    WriteRecipient(writer, certificate, written, wrapAlgorithm, protectedKey);
                }

                WriteContent(writer, cek, plain);
            }
        }

        return writer.Encode();
    }

    /// <summary>Gets a constructed context tag.</summary>
    /// <param name="number">The tag number.</param>
    /// <returns>The tag.</returns>
    private static Asn1Tag Context(int number) => new(TagClass.ContextSpecific, number, true);

    /// <summary>Writes one RecipientEncryptedKey.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="certificate">The recipient.</param>
    /// <param name="name">How to name it.</param>
    /// <param name="wrapped">The wrapped key.</param>
    private static void WriteEncryptedKey(AsnWriter writer, X509Certificate2 certificate, CmsRecipientName name, byte[] wrapped)
    {
        using (writer.PushSequence())
        {
            CmsRecipientNames.Write(writer, certificate, name);
            writer.WriteOctetString(wrapped);
        }
    }

    /// <summary>Gets the DER of the wrap algorithm identifier.</summary>
    /// <returns>The identifier, or an empty array when the wrap is left out.</returns>
    private byte[] WrapAlgorithm()
    {
        if (Wrap is null)
        {
            return [];
        }

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(Wrap);
        }

        return writer.Encode();
    }

    /// <summary>Derives the key-encryption key and wraps the content key.</summary>
    /// <param name="ephemeral">The originator's key pair.</param>
    /// <param name="recipient">The recipient's public key.</param>
    /// <param name="wrapAlgorithm">The wrap algorithm identifier.</param>
    /// <param name="cek">The content key.</param>
    /// <returns>The wrapped key.</returns>
    private byte[] Protect(ECDiffieHellman ephemeral, ECDiffieHellmanPublicKey recipient, byte[] wrapAlgorithm, byte[] cek)
    {
        var info = new AsnWriter(AsnEncodingRules.DER);
        using (info.PushSequence())
        {
            if (wrapAlgorithm.Length > 0)
            {
                info.WriteEncodedValue(wrapAlgorithm);
            }

            if (Ukm is not null)
            {
                using (info.PushSequence(Context(0)))
                {
                    info.WriteOctetString(Ukm);
                }
            }

            var bits = new byte[CounterLength];
            BinaryPrimitives.WriteInt32BigEndian(bits, WrapLength * ByteBits);
            using (info.PushSequence(Context(SecondTag)))
            {
                info.WriteOctetString(bits);
            }
        }

        var shared = info.Encode();
        var kek = new List<byte>();
        for (var counter = 1; kek.Count < WrapLength; counter++)
        {
            var append = new byte[CounterLength + shared.Length];
            BinaryPrimitives.WriteInt32BigEndian(append, counter);
            shared.CopyTo(append, CounterLength);
            kek.AddRange(ephemeral.DeriveKeyFromHash(recipient, Hash, null, append));
        }

        using var aes = Aes.Create();
        aes.SetKey(kek.ToArray().AsSpan(0, WrapLength));
        var wrapped = new byte[cek.Length + AesKeyWrapping.BlockLength];
        _ = AesKeyWrapping.TryWrap(aes, cek, wrapped);
        return wrapped;
    }

    /// <summary>Writes the originatorInfo field when asked.</summary>
    /// <param name="writer">The writer, inside the EnvelopedData.</param>
    private void WriteOriginatorInfo(AsnWriter writer)
    {
        if (!OriginatorInfo)
        {
            return;
        }

        using (writer.PushSequence(Context(0)))
        {
            writer.WriteNull();
        }
    }

    /// <summary>Writes recipients of other kinds: a KEK recipient and a password recipient.</summary>
    /// <param name="writer">The writer, inside the recipients.</param>
    private void WriteOtherKinds(AsnWriter writer)
    {
        if (!OtherKinds)
        {
            return;
        }

        using (writer.PushSequence(Context(SecondTag)))
        {
            writer.WriteInteger(KekVersion);
        }

        using (writer.PushSequence(Context(PasswordTag)))
        {
            writer.WriteInteger(0);
        }
    }

    /// <summary>Writes the KeyAgreeRecipientInfo.</summary>
    /// <param name="writer">The writer, inside the recipients.</param>
    /// <param name="certificate">The recipient.</param>
    /// <param name="point">The originator's point.</param>
    /// <param name="wrapAlgorithm">The wrap algorithm identifier.</param>
    /// <param name="wrapped">The wrapped key.</param>
    private void WriteRecipient(AsnWriter writer, X509Certificate2 certificate, byte[] point, byte[] wrapAlgorithm, byte[] wrapped)
    {
        using (writer.PushSequence(Context(1)))
        {
            writer.WriteInteger(AgreementVersion);
            WriteOriginator(writer, point);
            if (Ukm is not null)
            {
                using (writer.PushSequence(Context(1)))
                {
                    writer.WriteOctetString(Ukm);
                }
            }

            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(Scheme);
                if (wrapAlgorithm.Length > 0)
                {
                    writer.WriteEncodedValue(wrapAlgorithm);
                }

                if (StrayAfterWrap)
                {
                    writer.WriteNull();
                }
            }

            using (writer.PushSequence())
            {
                if (OtherKeyFirst)
                {
                    WriteEncryptedKey(writer, certificate, CmsRecipientName.OtherSerial, wrapped);
                }

                WriteEncryptedKey(writer, certificate, Name, wrapped);
            }
        }
    }

    /// <summary>Writes the originator.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="point">The point.</param>
    private void WriteOriginator(AsnWriter writer, byte[] point)
    {
        using (writer.PushSequence(Context(0)))
        {
            if (Originator == CmsOriginatorShape.KeyIdentifier)
            {
                writer.WriteOctetString([1], new Asn1Tag(TagClass.ContextSpecific, 0));
                return;
            }

            using (writer.PushSequence(Context(1)))
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(Originator == CmsOriginatorShape.OtherAlgorithm ? "1.2.840.113549.1.1.1" : "1.2.840.10045.2.1");
                }

                writer.WriteBitString(point);
            }
        }
    }

    /// <summary>Writes the EncryptedContentInfo.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="cek">The content key.</param>
    /// <param name="plain">The content.</param>
    private void WriteContent(AsnWriter writer, byte[] cek, byte[] plain)
    {
        var iv = RandomNumberGenerator.GetBytes(Block);
        using var aes = Aes.Create();
        aes.SetKey(cek);
        var cipher = aes.EncryptCbc(plain, iv);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier("1.2.840.113549.1.7.1");
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(Cipher);
                if (Content == CmsContentShape.NullIv)
                {
                    writer.WriteNull();
                }
                else
                {
                    writer.WriteOctetString(Content == CmsContentShape.ShortIv ? iv.AsSpan(1) : iv);
                }
            }

            WriteCiphertext(writer, cipher);
        }
    }

    /// <summary>Writes the encrypted content in the chosen shape.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="cipher">The cipher text.</param>
    private void WriteCiphertext(AsnWriter writer, byte[] cipher)
    {
        var tag = new Asn1Tag(TagClass.ContextSpecific, 0);
        switch (Content)
        {
            case CmsContentShape.Absent:
            {
                return;
            }

            case CmsContentShape.Constructed:
            {
                using (writer.PushSequence(Context(0)))
                {
                    writer.WriteOctetString(cipher.AsSpan(0, Block));
                    writer.WriteOctetString(cipher.AsSpan(Block));
                }

                return;
            }

            case CmsContentShape.Odd:
            {
                writer.WriteOctetString(cipher.AsSpan(1), tag);
                return;
            }

            case CmsContentShape.BadPadding:
            {
                // Flipping every bit of the byte chained into the last one turns the pad length into one over 16. The content
                // is at least a block long, so there is a block before the last.
                var bytes = cipher.ToArray();
                bytes[^(Block + 1)] ^= byte.MaxValue;
                writer.WriteOctetString(bytes, tag);
                return;
            }

            default:
            {
                writer.WriteOctetString(cipher, tag);
                return;
            }
        }
    }
}
