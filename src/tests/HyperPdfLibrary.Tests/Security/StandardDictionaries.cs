// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>
/// Builds <c>/Encrypt</c> dictionaries of every standard handler revision in memory, so a test can change one entry and
/// see what the handler does. Revisions 2 to 4 follow algorithms 2 to 5 of ISO 32000-2; revisions 6 and 7 come from the
/// library's writer.
/// </summary>
internal static class StandardDictionaries
{
    /// <summary>The permissions written into the dictionaries.</summary>
    internal const int Permissions = -3904;

    /// <summary>Revision 2.</summary>
    internal const int Revision2 = 2;

    /// <summary>Revision 3.</summary>
    internal const int Revision3 = 3;

    /// <summary>Revision 4.</summary>
    internal const int Revision4 = 4;

    /// <summary>Revision 6.</summary>
    internal const int Revision6 = 6;

    /// <summary>Revision 7.</summary>
    internal const int Revision7 = 7;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The length of an entry of revisions 2 to 4.</summary>
    private const int LegacyEntry = 32;

    /// <summary>The bytes of a user entry that revisions 3 and 4 compare.</summary>
    private const int LegacyHalf = 16;

    /// <summary>The extra RC4 rounds of revisions 3 and 4.</summary>
    private const int ExtraRounds = 19;

    /// <summary>Builds the dictionary of a revision 2, 3 or 4 file with a crypt filter for revision 4.</summary>
    /// <param name="names">The name table.</param>
    /// <param name="secrets">The revision, key length, metadata flag, passwords and file id.</param>
    /// <returns>The dictionary.</returns>
    internal static PdfDictionary Legacy(PdfNameTable names, LegacySecrets secrets)
    {
        var (revision, keyLength, encryptMetadata, userPassword, ownerPassword, firstId) = secrets;
        var user = PdfPasswordAlgorithms.EncodeLegacyPassword(userPassword);
        var owner = OwnerEntry(revision, keyLength, PdfPasswordAlgorithms.EncodeLegacyPassword(ownerPassword), user);
        var key = PdfPasswordAlgorithms.ComputeKey(user, new(owner, Permissions, firstId, revision, keyLength, encryptMetadata || revision < Revision4));
        var dictionary = Base(VersionOf(revision), revision);
        dictionary.Set(KnownName.Length, PdfValue.FromInteger(keyLength * ByteBits));
        dictionary.Set(KnownName.O, PdfValue.FromString(owner));
        dictionary.Set(KnownName.U, PdfValue.FromString(UserEntry(revision, key, firstId)));
        if (!encryptMetadata)
        {
            dictionary.Set(KnownName.EncryptMetadata, PdfValue.FromBoolean(false));
        }

        if (revision == Revision4)
        {
            AddFilter(names, dictionary, KnownName.AESV2, keyLength);
        }

        return dictionary;
    }

    /// <summary>Builds the dictionary of a revision 6 or 7 file through the library's writer, with a random file key.</summary>
    /// <param name="names">The name table.</param>
    /// <param name="gcm">Whether to write revision 7 with AES-GCM.</param>
    /// <param name="userPassword">The user password.</param>
    /// <param name="ownerPassword">The owner password.</param>
    /// <returns>The dictionary.</returns>
    internal static PdfDictionary Modern(PdfNameTable names, bool gcm, string userPassword, string ownerPassword)
    {
        var algorithm = gcm ? PdfEncryptionAlgorithm.Aes256Gcm : PdfEncryptionAlgorithm.Aes256;
        var entries = StandardEncryptionWriter.Create(gcm ? Revision7 : Revision6, userPassword, ownerPassword, Permissions, true, [], RandomNumberGenerator.Fill);
        return PdfEncryptionDictionaries.Standard(names, algorithm, entries, true);
    }

    /// <summary>Makes a dictionary with the filter, version, revision and permissions.</summary>
    /// <param name="version">The /V value.</param>
    /// <param name="revision">The /R value.</param>
    /// <returns>The dictionary.</returns>
    internal static PdfDictionary Base(int version, int revision)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.Standard));
        dictionary.Set(KnownName.V, PdfValue.FromInteger(version));
        dictionary.Set(KnownName.R, PdfValue.FromInteger(revision));
        dictionary.Set(KnownName.P, PdfValue.FromInteger(Permissions));
        return dictionary;
    }

    /// <summary>Adds a crypt filter named StdCF as the filter of strings and streams.</summary>
    /// <param name="names">The name table.</param>
    /// <param name="dictionary">The /Encrypt dictionary.</param>
    /// <param name="method">The /CFM value.</param>
    /// <param name="length">The filter's /Length, or zero to leave it out.</param>
    internal static void AddFilter(PdfNameTable names, PdfDictionary dictionary, KnownName method, int length)
    {
        var filter = new PdfDictionary(null);
        filter.Set(KnownName.CFM, PdfValue.FromName(method));
        if (length != 0)
        {
            filter.Set(KnownName.Length, PdfValue.FromInteger(length));
        }

        PdfEncryptionDictionaries.SetDefaultFilter(dictionary, names.Intern("StdCF"u8), filter);
    }

    /// <summary>Gets the /V that goes with a legacy revision.</summary>
    /// <param name="revision">The revision.</param>
    /// <returns>The version: 1, 2 or 4.</returns>
    private static int VersionOf(int revision) => revision switch
    {
        Revision2 => 1,
        Revision3 => Revision2,
        _ => Revision4,
    };

    /// <summary>Computes /O with algorithm 3.</summary>
    /// <param name="revision">The revision.</param>
    /// <param name="keyLength">The key length.</param>
    /// <param name="owner">The owner password bytes.</param>
    /// <param name="user">The user password bytes.</param>
    /// <returns>The entry.</returns>
    private static byte[] OwnerEntry(int revision, int keyLength, byte[] owner, byte[] user)
    {
        var padded = new byte[LegacyEntry];
        PdfPasswordAlgorithms.PadPassword(owner, padded);
        var digest = new byte[Md5.HashLength];
        _ = Md5.HashData(padded, digest);
        for (var i = 0; revision > Revision2 && i < PdfPasswordAlgorithms.Md5Rounds; i++)
        {
            _ = Md5.HashData(digest, digest);
        }

        var entry = new byte[LegacyEntry];
        PdfPasswordAlgorithms.PadPassword(user, entry);
        Rc4.Apply(digest.AsSpan(0, keyLength), entry);
        if (revision > Revision2)
        {
            PdfPasswordAlgorithms.ApplyRoundKeys(digest.AsSpan(0, keyLength), entry, 1, ExtraRounds);
        }

        return entry;
    }

    /// <summary>Computes /U with algorithm 4 or 5.</summary>
    /// <param name="revision">The revision.</param>
    /// <param name="key">The file key.</param>
    /// <param name="firstId">The first file id.</param>
    /// <returns>The entry.</returns>
    private static byte[] UserEntry(int revision, byte[] key, byte[] firstId)
    {
        var entry = new byte[LegacyEntry];
        if (revision == Revision2)
        {
            PdfPasswordAlgorithms.Padding.CopyTo(entry);
            Rc4.Apply(key, entry);
            return entry;
        }

        byte[] input = [.. PdfPasswordAlgorithms.Padding, .. firstId];
        _ = Md5.HashData(input, entry.AsSpan(0, LegacyHalf));
        Rc4.Apply(key, entry.AsSpan(0, LegacyHalf));
        PdfPasswordAlgorithms.ApplyRoundKeys(key, entry.AsSpan(0, LegacyHalf), 1, ExtraRounds);
        return entry;
    }
}
