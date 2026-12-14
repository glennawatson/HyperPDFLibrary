// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the less common shapes of the standard handler: unusual passwords and crypt filter entries.</summary>
public sealed class StandardPasswordVariantFuzzTests
{
    /// <summary>The number of files sampled.</summary>
    private const int Samples = 6;

    /// <summary>The revision of AES-128 crypt filters.</summary>
    private const int Revision4 = 4;

    /// <summary>The revision of AES-256.</summary>
    private const int Revision6 = 6;

    /// <summary>The bytes of a 128-bit key.</summary>
    private const int KeyLength = 16;

    /// <summary>The bytes of a revision 6 hash.</summary>
    private const int HashLength = 32;

    /// <summary>The bytes of a salt.</summary>
    private const int SaltLength = 8;

    /// <summary>The bytes of the /U entry mixed into an owner hash.</summary>
    private const int UserDataLength = 48;

    /// <summary>The most bytes of a revision 6 password.</summary>
    private const int MaxPassword = 127;

    /// <summary>The longest password sampled.</summary>
    private const int LongestPassword = 254;

    /// <summary>The first part of the file id.</summary>
    private static readonly byte[] FirstId = [1, 2, 3, 4];

    /// <summary>The CPU's AES rounds and the platform's cipher give one hash.</summary>
    [Test]
    public void HashesAlikeWithAndWithoutCpuInstructions() =>
        Gen.Select(Gen.Byte.Array[0, MaxPassword], Gen.Byte.Array[SaltLength], Gen.Bool, Gen.Byte.Array[UserDataLength]).Sample(
            static (password, salt, owner, userData) =>
            {
                Span<byte> accelerated = stackalloc byte[HashLength];
                Span<byte> managed = stackalloc byte[HashLength];
                Span<byte> picked = stackalloc byte[HashLength];
                var extra = owner ? userData : [];
                PdfPasswordAlgorithms.Hash256(password, salt, extra, Revision6, accelerated, AesCbcNoPadding.IsAccelerated);
                PdfPasswordAlgorithms.Hash256(password, salt, extra, Revision6, managed, false);
                PdfPasswordAlgorithms.Hash256(password, salt, extra, Revision6, picked);
                return accelerated.SequenceEqual(managed) && accelerated.SequenceEqual(picked);
            },
            iter: Samples);

    /// <summary>Passwords outside the document encoding, and ones Unicode cannot normalise, keep their characters.</summary>
    [Test]
    public void EncodesUnusualPasswords() =>
        Gen.String[Gen.Char['a', 'z'], 0, KeyLength].Sample(static text =>
        {
            var latin = $"{text}Ω";
            var nul = $"{text}\0";
            var broken = $"{text}\uD800";
            return PdfPasswordAlgorithms.EncodeLegacyPassword(latin).AsSpan().SequenceEqual(Encoding.Latin1.GetBytes(latin))
                && PdfPasswordAlgorithms.EncodeLegacyPassword(nul).Length == nul.Length
                && PdfPasswordAlgorithms.EncodeLegacyPassword(nul)[^1] == 0
                && PdfPasswordAlgorithms.EncodeLegacyPassword(null).Length == 0
                && PdfPasswordAlgorithms.NormalizePassword(broken) == broken
                && PdfPasswordAlgorithms.NormalizePassword(null).Length == 0;
        });

    /// <summary>A password longer than 127 bytes is cut, and an empty owner password is the user's.</summary>
    [Test]
    public void CutsLongPasswordsAndDefaultsTheOwner() =>
        Gen.Select(Gen.Char['a', 'z'], Gen.Int[MaxPassword + 1, LongestPassword], Gen.Bool).Sample(
            static (letter, length, gcm) =>
            {
                var password = new string(letter, length);
                var names = new PdfNameTable();
                var dictionary = StandardDictionaries.Modern(names, gcm, password, string.Empty);
                var result = PdfSecurityHandler.TryCreate(dictionary, [], password[..MaxPassword], out var handler);
                using var opened = handler;
                return result == (gcm && !AesGcmCipher.IsSupported ? PdfSecurityResult.UnsupportedCipher : PdfSecurityResult.Success)
                    && (opened is null || opened.Role == PdfSecurityRole.Owner);
            },
            iter: Samples);

    /// <summary>A version 4 file takes its key length from the filter or the dictionary, and reads a missing filter as none.</summary>
    [Test]
    public void ReadsVersionFourFilterEntries() =>
        Gen.String[Gen.Char['a', 'z'], 1, KeyLength].Sample(
            static password =>
            {
                var names = new PdfNameTable();
                var secrets = new LegacySecrets(Revision4, KeyLength, true, password, $"{password}!", FirstId);

                var noLength = StandardDictionaries.Legacy(names, secrets);
                StandardDictionaries.AddFilter(names, noLength, KnownName.AESV2, 0);

                var noFilters = StandardDictionaries.Legacy(names, secrets);
                _ = noFilters.Remove(KnownName.CF);

                var emptyFilters = StandardDictionaries.Legacy(names, secrets);
                emptyFilters.Set(KnownName.CF, PdfValue.FromDictionary(new(null)));

                return Array.TrueForAll(
                    [noLength, noFilters, emptyFilters],
                    dictionary =>
                    {
                        var result = PdfSecurityHandler.TryCreate(dictionary, FirstId, password, out var handler);
                        using var opened = handler;
                        return result == PdfSecurityResult.Success;
                    });
            },
            iter: Samples);

    /// <summary>Revision 6 allows AES-256 and no encryption only.</summary>
    [Test]
    public void RefusesShortCiphersForRevisionSix() =>
        Gen.Byte.Array[KeyLength].Sample(
            static id =>
            {
                var names = new PdfNameTable();
                var rc4 = StandardDictionaries.Modern(names, false, "u", "o");
                StandardDictionaries.AddFilter(names, rc4, KnownName.V2, KeyLength);
                var none = StandardDictionaries.Modern(names, false, "u", "o");
                _ = none.Remove(KnownName.CF);
                var refused = PdfSecurityHandler.TryCreate(rc4, id, "u", out var first);
                var opened = PdfSecurityHandler.TryCreate(none, id, "u", out var second);
                using var firstHandler = first;
                using var secondHandler = second;
                return refused != PdfSecurityResult.Success && opened == PdfSecurityResult.Success;
            },
            iter: Samples);

    /// <summary>An embedded file stream with no filter of its own uses /EFF; other streams use /StmF.</summary>
    [Test]
    public void EmbeddedFilesUseTheirOwnFilter() =>
        Gen.Bool.Sample(
            static embedded =>
            {
                var names = new PdfNameTable();
                var dictionary = StandardDictionaries.Modern(names, false, "u", "o");
                var filter = names.Intern("StdCF"u8);
                dictionary.Set(KnownName.EFF, PdfValue.FromName(filter));
                _ = PdfSecurityHandler.TryCreate(dictionary, [], "u", out var handler);
                using var opened = handler!;
                var stream = new PdfDictionary(null);
                stream.Set(KnownName.Type, PdfValue.FromName(embedded ? KnownName.EmbeddedFile : KnownName.XObject));
                return StreamCrypt.Choose(stream, opened) == (embedded ? new(false, filter) : new(false, default));
            },
            iter: Samples);

    /// <summary>A file written for revision 4 or 6 opens with its passwords.</summary>
    [Test]
    public void WritesEveryRevision() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (modern, metadata) =>
            {
                var entries = StandardEncryptionWriter.Create(modern ? Revision6 : Revision4, "u", null, StandardDictionaries.Permissions, metadata, FirstId, RandomNumberGenerator.Fill);
                var algorithm = modern ? PdfEncryptionAlgorithm.Aes256 : PdfEncryptionAlgorithm.Aes128;
                var dictionary = PdfEncryptionDictionaries.Standard(new(), algorithm, entries, metadata);
                var result = PdfSecurityHandler.TryCreate(dictionary, FirstId, "u", out var handler);
                using var opened = handler;
                return result == PdfSecurityResult.Success && opened!.EncryptMetadata == metadata;
            },
            iter: Samples);
}
