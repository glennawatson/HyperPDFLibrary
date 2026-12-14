// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the public-key security handler reads its dictionary and reports each recipient failure.</summary>
public sealed class PublicKeyHandlerFuzzTests
{
    /// <summary>The number of dictionaries sampled.</summary>
    private const int Samples = 4;

    /// <summary>The bytes of an envelope too short for a seed and permissions.</summary>
    private const int ShortSeed = 10;

    /// <summary>A recipient longer than the longest accepted.</summary>
    private const int TooLong = (1 << 20) + 1;

    /// <summary>More recipients than are read.</summary>
    private const int TooMany = 257;

    /// <summary>The permission bit that makes a recipient the owner.</summary>
    private const int ChangeEncryption = 2;

    /// <summary>The bytes of an AES-128 key.</summary>
    private const int ShortKey = 16;

    /// <summary>The bits of an AES-256 key.</summary>
    private const int LongBits = 256;

    /// <summary>The bits of a 128-bit key.</summary>
    private const int ShortBits = 128;

    /// <summary>The /V of AES-256.</summary>
    private const int Version5 = 5;

    /// <summary>The /V of crypt filters.</summary>
    private const int Version4 = 4;

    /// <summary>The /V of RC4 without crypt filters.</summary>
    private const int Version2 = 2;

    /// <summary>A recipient's RSA certificate.</summary>
    private static readonly X509Certificate2 Recipient = RecipientCertificates.Rsa();

    /// <summary>A certificate no list names.</summary>
    private static readonly X509Certificate2 Stranger = RecipientCertificates.Rsa();

    /// <summary>Each shape of dictionary opens for its recipient, with the role and permissions of its list.</summary>
    [Test]
    public void OpensEveryShapeForItsRecipient() =>
        Gen.Select(Gen.Int, Gen.Bool).Sample(
            static (permissions, metadata) =>
            {
                var envelope = PublicKeyPdf.Envelope(permissions, Recipient);
                var list = PdfValue.FromArray(new(null, [PdfValue.FromString(envelope)]));
                var names = new PdfNameTable();
                PdfDictionary[] dictionaries =
                [
                    Filtered(names, Version5, KnownName.AESV3, LongBits, list, metadata),
                    Filtered(names, Version4, KnownName.AESV2, ShortKey, list, metadata),
                    Filtered(names, Version4, KnownName.V2, 0, list, metadata),
                    Plain(Version2, PdfValue.FromString(envelope), PdfValue.FromInteger(ShortBits)),
                    Plain(Version2, list, default),
                ];
                var role = (permissions & ChangeEncryption) != 0 ? PdfSecurityRole.Owner : PdfSecurityRole.User;
                return Array.TrueForAll(
                    dictionaries,
                    dictionary =>
                    {
                        var result = PdfSecurityHandler.TryCreate(dictionary, [], null, Recipient, out var handler);
                        using var opened = handler;
                        return PdfSecurityHandler.IsPublicKey(dictionary) && result == PdfSecurityResult.Success
                            && opened!.Permissions == permissions && opened.Role == role;
                    });
            },
            iter: Samples);

    /// <summary>A recipient list that is missing, oversized or not made of strings leaves the dictionary damaged.</summary>
    [Test]
    public void RefusesBadRecipientLists() =>
        Gen.Select(Gen.Byte.Array[1, ShortKey], Gen.Int, Gen.Int[TooLong, TooLong + ShortKey], Gen.Int[TooMany, TooMany + ShortKey]).Sample(
            static (bytes, number, length, count) =>
            {
                var item = PdfValue.FromString(bytes);
                PdfValue[] lists =
                [
                    default,
                    PdfValue.FromInteger(number),
                    PdfValue.FromString([]),
                    PdfValue.FromString(new byte[length]),
                    PdfValue.FromArray(new(null, [])),
                    PdfValue.FromArray(new(null, [.. Enumerable.Repeat(item, count)])),
                    PdfValue.FromArray(new(null, [item, PdfValue.FromInteger(number)])),
                    PdfValue.FromArray(new(null, [PdfValue.FromString([])])),
                ];
                return Array.TrueForAll(lists, static list => Open(Plain(Version2, list, default), Recipient) == PdfSecurityResult.Damaged);
            },
            iter: Samples);

    /// <summary>Each way a recipient fails has its own result, and a key length the ciphers cannot use is unsupported.</summary>
    [Test]
    public void ReportsEveryRecipientFailure() =>
        Gen.Int.Sample(
            static permissions =>
            {
                using var elliptic = RecipientCertificates.EllipticCurve(ECCurve.NamedCurves.nistP256);
                using var publicOnly = RecipientCertificates.PublicOnly(Recipient);
                var good = PdfValue.FromString(PublicKeyPdf.Envelope(permissions, Recipient));
                var junk = PdfValue.FromString([1]);
                var strange = PdfValue.FromString(new CmsEnvelopeShape { Scheme = "1.2.3" }.Build(elliptic, new byte[ShortKey]));
                var envelope = new EnvelopedCms(new(new byte[ShortSeed]));
                envelope.Encrypt(new CmsRecipient(Recipient));
                var tooShort = PdfValue.FromString(envelope.Encode());
                return Open(Plain(Version2, good, default), null) == PdfSecurityResult.CertificateRequired
                    && Open(Plain(Version2, good, default), Stranger) == PdfSecurityResult.CertificateRequired
                    && Open(Plain(Version2, good, default), publicOnly) == PdfSecurityResult.PrivateKeyRequired
                    && Open(Plain(Version2, strange, default), elliptic) == PdfSecurityResult.UnsupportedRecipient
                    && Open(Plain(Version2, junk, default), Recipient) == PdfSecurityResult.RecipientDamaged
                    && Open(Plain(Version2, tooShort, default), Recipient) == PdfSecurityResult.RecipientDamaged
                    && Open(Plain(Version2, good, PdfValue.FromInteger(-1)), Recipient) == PdfSecurityResult.UnsupportedHandler
                    && Open(Plain(Version2, good, PdfValue.FromInteger(0)), Recipient) == PdfSecurityResult.UnsupportedHandler
                    && Open(Plain(Version4, good, default), Recipient) != PdfSecurityResult.Damaged;
            },
            iter: Samples);

    /// <summary>Only a dictionary with recipients, and not the standard handler's, is public-key.</summary>
    [Test]
    public void RecognisesPublicKeyDictionaries() =>
        Gen.Byte.Array[1, ShortKey].Sample(static recipient =>
        {
            var names = new PdfNameTable();
            var list = PdfValue.FromString(recipient);
            var standard = StandardDictionaries.Base(Version2, Version2);
            standard.Set(KnownName.Recipients, list);
            var bare = new PdfDictionary(null);
            var filtered = Filtered(names, Version4, KnownName.AESV2, ShortKey, default, true);
            var missing = new PdfDictionary(null);
            missing.Set(KnownName.CF, PdfValue.FromDictionary(new(null)));
            return !PdfSecurityHandler.IsPublicKey(standard)
                && !PdfSecurityHandler.IsPublicKey(bare)
                && !PdfSecurityHandler.IsPublicKey(filtered)
                && !PdfSecurityHandler.IsPublicKey(missing)
                && PdfSecurityHandler.IsPublicKey(Filtered(names, Version4, KnownName.AESV2, ShortKey, list, true))
                && PdfSecurityHandler.TryCreate(standard, [], null, null, out _) != PdfSecurityResult.Success;
        });

    /// <summary>Opens a public-key dictionary.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The result.</returns>
    private static PdfSecurityResult Open(PdfDictionary dictionary, X509Certificate2? certificate)
    {
        var result = PdfSecurityHandler.TryCreatePublicKey(dictionary, certificate, out var handler);
        handler?.Dispose();
        return result;
    }

    /// <summary>Builds a dictionary whose recipients are in the dictionary itself.</summary>
    /// <param name="version">The /V value.</param>
    /// <param name="recipients">The /Recipients value.</param>
    /// <param name="length">The /Length value, or null to leave it out.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Plain(int version, PdfValue recipients, PdfValue length)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.V, PdfValue.FromInteger(version));
        if (!recipients.IsNull)
        {
            dictionary.Set(KnownName.Recipients, recipients);
        }

        if (!length.IsNull)
        {
            dictionary.Set(KnownName.Length, length);
        }

        return dictionary;
    }

    /// <summary>Builds a dictionary whose recipients are in its default crypt filter.</summary>
    /// <param name="names">The names.</param>
    /// <param name="version">The /V value.</param>
    /// <param name="method">The filter's method.</param>
    /// <param name="length">The filter's /Length, or zero to leave it out.</param>
    /// <param name="recipients">The filter's /Recipients, or null.</param>
    /// <param name="metadata">Whether metadata is encrypted.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Filtered(PdfNameTable names, int version, KnownName method, int length, PdfValue recipients, bool metadata)
    {
        var filter = new PdfDictionary(null);
        filter.Set(KnownName.CFM, PdfValue.FromName(method));
        if (length != 0)
        {
            filter.Set(KnownName.Length, PdfValue.FromInteger(length));
        }

        if (!recipients.IsNull)
        {
            filter.Set(KnownName.Recipients, recipients);
        }

        filter.Set(KnownName.EncryptMetadata, PdfValue.FromBoolean(metadata));
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.V, PdfValue.FromInteger(version));
        PdfEncryptionDictionaries.SetDefaultFilter(dictionary, names.Intern("DefaultCryptFilter"u8), filter);
        return dictionary;
    }
}
