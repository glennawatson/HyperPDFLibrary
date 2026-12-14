// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when the encryption dictionary requires a PDF MAC, and the token writer's refusals.</summary>
public sealed class PdfMacRequirementFuzzTests
{
    /// <summary>The number of files sampled.</summary>
    private const int Samples = 8;

    /// <summary>The bytes of a file header, too few to hold a document.</summary>
    private const int HeaderLength = 9;

    /// <summary>The size of the cross-reference table of the revision.</summary>
    private const int TableSize = 2;

    /// <summary>The bytes of <c>/Perms</c>.</summary>
    private const int PermsLength = 16;

    /// <summary>Where the marker sits in <c>/Perms</c>.</summary>
    private const int MarkerOffset = 9;

    /// <summary>The bytes of a file key.</summary>
    private const int KeyLength = 32;

    /// <summary>A key too short to wrap.</summary>
    private const int ShortKey = 8;

    /// <summary>The longest digest.</summary>
    private const int LongestDigest = 64;

    /// <summary>The /V below which no MAC is required.</summary>
    private const int Version4 = 4;

    /// <summary>The /V of AES-256.</summary>
    private const int Version5 = 5;

    /// <summary>A handler of a file encrypted with AES-256.</summary>
    private static readonly PdfSecurityHandler Handler = Open();

    /// <summary>Bit 13 clear in /P requires a MAC; set, only an authentic /Perms that clears it does.</summary>
    [Test]
    public void FollowsTheDictionaryAndItsPermsBlock() =>
        Gen.Int.Sample(static flags =>
        {
            var permits = flags & ~PdfMacRequirement.Bit13;
            var set = flags | PdfMacRequirement.Bit13;
            var marked = Perms(flags, true);
            var unmarked = Perms(permits, false);
            return !PdfMacRequirement.IsRequired(Encrypt(Version4, permits, null), Handler)
                && PdfMacRequirement.IsRequired(Encrypt(Version5, permits, null), Handler)
                && !PdfMacRequirement.IsRequired(Encrypt(Version5, set, null), Handler)
                && !PdfMacRequirement.IsRequired(Encrypt(Version5, set, new byte[1]), Handler)
                && !PdfMacRequirement.IsRequired(Encrypt(Version5, set, unmarked), Handler)
                && PdfMacRequirement.IsRequired(Encrypt(Version5, set, marked), Handler) == ((flags & PdfMacRequirement.Bit13) == 0);
        });

    /// <summary>A public-key file takes its permissions from the recipient's data.</summary>
    [Test]
    public void ReadsPublicKeyPermissionsFromTheHandler() =>
        Gen.Byte.Array[1, PermsLength].Sample(static recipient =>
        {
            var encrypt = Encrypt(Version5, 0, null);
            _ = encrypt.Remove(KnownName.Filter);
            encrypt.Set(KnownName.Recipients, PdfValue.FromString(recipient));
            return PdfMacRequirement.IsRequired(encrypt, Handler) == ((Handler.Permissions & PdfMacRequirement.Bit13) == 0);
        });

    /// <summary>The permissions block is read only with a 32-byte key and a 16-byte block that carries the marker.</summary>
    [Test]
    public void ReadsOnlyAuthenticPermsBlocks() =>
        Gen.Int.Sample(static flags =>
        {
            var perms = Perms(flags, true);
            return PdfMacRequirement.TryReadPermsFlags(perms, Handler.FileKey, out var read) && read == flags
                && !PdfMacRequirement.TryReadPermsFlags(perms.AsSpan(1), Handler.FileKey, out _)
                && !PdfMacRequirement.TryReadPermsFlags(perms, Handler.FileKey[..PermsLength], out _)
                && !PdfMacRequirement.TryReadPermsFlags(Perms(flags, false), Handler.FileKey, out _);
        });

    /// <summary>A revision cut short of its structure is invalid; one without a token or an /Encrypt follows the document.</summary>
    [Test]
    public void ChecksRevisionsThatCannotCarryAToken() =>
        Gen.Select(Gen.Bool, Gen.Int[1, HeaderLength]).Sample(
            static (required, cut) =>
            {
                var file = new RawPdf().Object(1, "<< /Type /Catalog >>").Table(TableSize, "/Root 1 0 R").ToArray();
                using var store = StoreOpening.Open(file, string.Empty);
                var whole = new PdfMacValidator.PdfMacShared([new(0, -1, 0, file.Length)], required);
                var broken = new PdfMacValidator.PdfMacShared([new(0, -1, 0, cut)], required);
                var unreadable = PdfMacValidator.CheckRevision(store, Handler, in broken, 0, CancellationToken.None);
                var plain = PdfMacValidator.CheckRevision(store, Handler, in whole, 0, CancellationToken.None);
                return unreadable.Status == PdfMacStatus.Invalid && plain.Status == (required ? PdfMacStatus.Missing : PdfMacStatus.NotApplicable);
            },
            iter: Samples);

    /// <summary>A revision without a token is missing one when the document or the revision's own /Encrypt requires it.</summary>
    [Test]
    public void RevisionsWithoutATokenFollowTheirEncryptDictionary() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (documentRequires, revisionRequires) =>
            {
                var protection = MacProtection.Standard(false, revisionRequires ? MacProtection.MacRequired : MacProtection.MacNotRequired);
                var file = MacPdf.Create(protection, MacToken.Sha256, false);
                using var store = StoreOpening.Open(file, AesGcmPdf.UserPassword);
                var shared = new PdfMacValidator.PdfMacShared([new(0, -1, 0, file.Length)], documentRequires);
                var result = PdfMacValidator.CheckRevision(store, store.Security!, in shared, 0, CancellationToken.None);
                return result.Status == (documentRequires || revisionRequires ? PdfMacStatus.Missing : PdfMacStatus.NotApplicable);
            },
            iter: Samples);

    /// <summary>The token writer refuses a digest the platform cannot make and a MAC key that cannot be wrapped.</summary>
    [Test]
    public void TokenWriterRefusesWhatItCannotMake() =>
        Gen.Select(Gen.Int[1, LongestDigest], Gen.Byte.Array[KeyLength]).Sample(static (length, key) =>
            PdfMacTokenWriter.RequireDigest(length) == length
            && Refuses(static () => _ = PdfMacTokenWriter.RequireDigest(0))
            && Refuses(() => _ = PdfMacTokenWriter.Wrap(key, key, key.AsSpan(0, ShortKey))));

    /// <summary>Gets whether an action fails with a cryptographic error.</summary>
    /// <param name="action">The action.</param>
    /// <returns>Whether it did.</returns>
    private static bool Refuses(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (CryptographicException)
        {
            return true;
        }
    }

    /// <summary>Opens the handler of a new AES-256 file.</summary>
    /// <returns>The handler.</returns>
    private static PdfSecurityHandler Open()
    {
        var dictionary = StandardDictionaries.Modern(new(), false, "u", "o");
        _ = PdfSecurityHandler.TryCreate(dictionary, [], "u", out var handler);
        return handler!;
    }

    /// <summary>Encrypts a permissions block with the file key.</summary>
    /// <param name="flags">The permission flags.</param>
    /// <param name="marked">Whether the block carries the marker.</param>
    /// <returns>The <c>/Perms</c> value.</returns>
    private static byte[] Perms(int flags, bool marked)
    {
        var block = new byte[PermsLength];
        BinaryPrimitives.WriteInt32LittleEndian(block, flags);
        if (marked)
        {
            "adb"u8.CopyTo(block.AsSpan(MarkerOffset));
        }

        using var aes = Aes.Create();
        aes.SetKey(Handler.FileKey);
        return aes.EncryptEcb(block, PaddingMode.None);
    }

    /// <summary>Builds the standard handler's encryption dictionary.</summary>
    /// <param name="version">The /V value.</param>
    /// <param name="permissions">The /P value.</param>
    /// <param name="perms">The /Perms value, or null to leave it out.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Encrypt(int version, int permissions, byte[]? perms)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.Standard));
        dictionary.Set(KnownName.V, PdfValue.FromInteger(version));
        dictionary.Set(KnownName.P, PdfValue.FromInteger(permissions));
        if (perms is not null)
        {
            dictionary.Set(KnownName.Perms, PdfValue.FromString(perms));
        }

        return dictionary;
    }
}
