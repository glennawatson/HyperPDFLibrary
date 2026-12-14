// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the standard security handler's ciphers, pooled instances and every rule that accepts or refuses an /Encrypt dictionary.</summary>
public sealed class PdfSecurityHandlerFuzzTests
{
    /// <summary>The number of dictionaries or handlers sampled.</summary>
    private const int Samples = 24;

    /// <summary>The number of password checks sampled; each one runs the hardened hash several times.</summary>
    private const int PasswordSamples = 6;

    /// <summary>The key length of AES-256.</summary>
    private const int KeyLength = 32;

    /// <summary>The block length of AES.</summary>
    private const int Block = 16;

    /// <summary>The most blocks in a padded value.</summary>
    private const int MaxBlocks = 4;

    /// <summary>More instances than the handler keeps, so that returning them finds every slot full.</summary>
    private const int ManyInstances = 24;

    /// <summary>A permission word that sets the revision's permission bits.</summary>
    private const int Permissions = -4;

    /// <summary>Revision 2.</summary>
    private const int Revision2 = StandardDictionaries.Revision2;

    /// <summary>Revision 3.</summary>
    private const int Revision3 = StandardDictionaries.Revision3;

    /// <summary>Revision 4, and version 4.</summary>
    private const int Revision4 = StandardDictionaries.Revision4;

    /// <summary>Revision 5, and version 5.</summary>
    private const int Revision5 = 5;

    /// <summary>Revision 6, and version 6.</summary>
    private const int Revision6 = StandardDictionaries.Revision6;

    /// <summary>Revision 7.</summary>
    private const int Revision7 = StandardDictionaries.Revision7;

    /// <summary>The first revision that does not exist.</summary>
    private const int Revision8 = 8;

    /// <summary>Version 2, the first with a variable key length.</summary>
    private const int Version2 = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The key length of 40-bit RC4.</summary>
    private const int ShortKey = 5;

    /// <summary>The first object number the object key is not mixed from.</summary>
    private const int MaxObjectNumber = 0xFFFFFF;

    /// <summary>The longest random password.</summary>
    private const int LongPassword = 40;

    /// <summary>The longest random file id, past the stack buffers.</summary>
    private const int LongId = 200;

    /// <summary>The most key bytes added to 40 bits.</summary>
    private const int ExtraKeyBytes = 2;

    /// <summary>The longest entry that is too short for revision 3.</summary>
    private const int ShortEntry = 15;

    /// <summary>Gets the method pairs a handler can hold: the 16-byte key methods, or the 32-byte key methods.</summary>
    private static Gen<CryptMethods> MethodPairs { get; } = Gen.OneOf(
        Gen.Select(Gen.OneOf(CryptMethod.None, CryptMethod.Rc4, CryptMethod.Aes128), Gen.OneOf(CryptMethod.None, CryptMethod.Rc4, CryptMethod.Aes128), static (a, b) => new CryptMethods(a, b)),
        Gen.Select(Gen.OneOf(CryptMethod.None, CryptMethod.Aes256, CryptMethod.AesGcm), Gen.OneOf(CryptMethod.None, CryptMethod.Aes256, CryptMethod.AesGcm), static (a, b) => new CryptMethods(a, b)));

    /// <summary>Every method decrypts what it encrypted, through the default methods and through named crypt filters.</summary>
    [Test]
    public void EncryptsAndDecryptsWithEveryMethod() =>
        Gen.Select(MethodPairs, Gen.Byte.Array[KeyLength], FuzzInputs.Bytes, Gen.Int[1, MaxObjectNumber]).Sample(
            static (pair, bytes, plain, number) =>
            {
                var (strings, streams) = (pair.Strings, pair.Streams);

                // RC4 and AES-128 keys come from a 16-byte file key; AES-256 and AES-GCM use a 32-byte one.
                var key = bytes.AsSpan(0, IsWide(strings) || IsWide(streams) ? KeyLength : Block).ToArray();
                var names = new PdfNameTable();
                var filters = new PdfDictionary(null);
                var filterName = names.Intern("Named"u8);
                var filter = new PdfDictionary(null);
                filter.Set(KnownName.CFM, PdfValue.FromName(FilterNameOf(streams)));
                filters.Set(filterName, PdfValue.FromDictionary(filter));
                using var handler = PdfSecurityHandler.CreateNew([.. key], Revision6, new(strings, streams), Permissions, true, filters);
                var id = new PdfObjectId(number, number % Block);
                var text = handler.EncryptString(id, plain);
                var body = handler.EncryptStream(id, plain);
                var named = handler.EncryptStream(id, plain, filterName);
                return handler.DecryptString(id, text).AsSpan().SequenceEqual(plain)
                    && handler.DecryptStream(id, body).AsSpan().SequenceEqual(plain)
                    && handler.DecryptStream(id, named, filterName).AsSpan().SequenceEqual(plain)
                    && handler.TryDecryptString(id, text, out var again) && again.AsSpan().SequenceEqual(plain)
                    && handler.TryDecryptStream(id, body, out var stream) && stream.AsSpan().SequenceEqual(plain)
                    && handler.TryDecryptStream(id, named, filterName, out var byName) && byName.AsSpan().SequenceEqual(plain)
                    && handler.MethodOf(filterName) == streams && handler.MethodOf(KnownName.Identity) == CryptMethod.None
                    && handler.MethodOf(names.Intern("Missing"u8)) == CryptMethod.None && handler.MethodOf(default) == CryptMethod.None
                    && handler.UsesRandomIv == (strings >= CryptMethod.Aes128 || streams >= CryptMethod.Aes128);
            },
            iter: Samples);

    /// <summary>Changed AES-GCM data is refused without returning any bytes.</summary>
    [Test]
    public void RefusesChangedGcmData() =>
        Gen.Select(Gen.Byte.Array[KeyLength], FuzzInputs.Bytes, Gen.Int.Positive).Sample(
            static (key, plain, at) =>
            {
                if (!AesGcm.IsSupported)
                {
                    return true;
                }

                using var handler = PdfSecurityHandler.CreateNew([.. key], Revision7, new(CryptMethod.AesGcm, CryptMethod.AesGcm), Permissions, true, new(null));
                var id = new PdfObjectId(1, 0);
                var cipher = handler.EncryptString(id, plain);
                cipher[at % cipher.Length] ^= 1;
                var refused = !handler.TryDecryptString(id, cipher, out var none) && none is null;
                try
                {
                    _ = handler.DecryptString(id, cipher);
                    return false;
                }
                catch (PdfException exception)
                {
                    return refused && exception.Error == PdfError.Format;
                }
            },
            iter: Samples);

    /// <summary>A trailing pad is dropped only when its length byte is between one and a block.</summary>
    [Test]
    public void OnlyPlausiblePadsAreDropped() =>
        Gen.Byte.Array[Block + Block].Sample(
            static content =>
            {
                foreach (var pad in new byte[] { 0, 1, Block, Block + 1, byte.MaxValue })
                {
                    byte[] raw = [.. content];
                    raw[^1] = pad;
                    var kept = pad is >= 1 and <= Block ? raw.Length - pad : raw.Length;
                    if (!PdfSecurityHandler.StripPlausiblePad(raw).AsSpan().SequenceEqual(raw.AsSpan(0, kept)))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>A wrongly padded AES value keeps its bytes, losing a trailing pad only when the length byte is plausible.</summary>
    [Test]
    public void KeepsBadlyPaddedPlainText() =>
        Gen.Select(Gen.Byte.Array[KeyLength], Gen.Int[1, MaxBlocks], Gen.Byte.Array[MaxBlocks * Block], Gen.Byte).Sample(
            static (key, blocks, content, pad) =>
            {
                var plain = content.AsSpan(0, blocks * Block).ToArray();
                plain[^1] = pad;
                var iv = content.AsSpan(0, Block).ToArray();
                using var aes = Aes.Create();
                aes.SetKey(key);
                byte[] cipher = [.. iv, .. aes.EncryptCbc(plain, iv, PaddingMode.None)];
                using var handler = PdfSecurityHandler.CreateNew([.. key], Revision6, new(CryptMethod.Aes256, CryptMethod.Aes256), Permissions, true, new(null));
                var decrypted = handler.DecryptString(new(1, 0), cipher);
                var expected = pad is >= 1 and <= Block ? plain.AsSpan(0, plain.Length - pad) : plain.AsSpan();
                return decrypted.AsSpan().SequenceEqual(expected) && handler.DecryptString(new(1, 0), iv).Length == 0;
            },
            iter: Samples);

    /// <summary>Returned instances beyond the pool's slots are disposed, and a disposed handler refuses every use.</summary>
    [Test]
    public void DisposalRefusesEveryUse() =>
        Gen.Byte.Array[KeyLength].Sample(
            static key =>
            {
                var handler = PdfSecurityHandler.CreateNew([.. key], Revision6, new(CryptMethod.Aes256, CryptMethod.Rc4), Permissions, true, new(null));
                var id = new PdfObjectId(1, 0);
                for (var i = 0; i < ManyInstances; i++)
                {
                    handler.ReturnAes(Aes.Create());
                }

                var held = handler.FileKey.SequenceEqual(key);
                handler.Dispose();
                handler.Dispose();
                handler.ReturnAes(Aes.Create());
                return held && Disposed(() => handler.EncryptString(id, key)) && Disposed(() => handler.EncryptStream(id, key))
                    && Disposed(() => handler.DecryptString(id, key)) && Disposed(() => handler.DecryptStream(id, key))
                    && Disposed(() => _ = handler.FileKey.Length);
            },
            iter: Samples);

    /// <summary>Revisions 2 to 4 open with the user and the owner password, whatever the id's length, and refuse another password.</summary>
    [Test]
    public void OpensLegacyRevisionsWithEitherPassword() =>
        Gen.Select(Gen.Int[Revision2, Revision4], Gen.Bool, Gen.Char.AlphaNumeric.Array[0, LongPassword], Gen.Byte.Array[0, LongId], Gen.Int[0, ExtraKeyBytes]).Sample(
            static (revision, metadata, password, firstId, size) =>
            {
                var names = new PdfNameTable();
                var keyLength = revision switch
                {
                    Revision2 => ShortKey,
                    Revision3 => ShortKey + size,
                    _ => Block,
                };
                var user = $"u{new string(password)}";
                var owner = $"o{new string(password)}";
                var dictionary = StandardDictionaries.Legacy(names, new(revision, keyLength, metadata, user, owner, firstId));
                return Opens(dictionary, firstId, user, PdfSecurityRole.User)
                    && Opens(dictionary, firstId, owner, PdfSecurityRole.Owner)
                    && PdfSecurityHandler.TryCreate(dictionary, firstId, "x", out var none) == PdfSecurityResult.WrongPassword && none is null;
            },
            iter: Samples);

    /// <summary>Revisions 6 and 7 open with both passwords, and refuse wrong passwords and cut entries.</summary>
    [Test]
    public void OpensModernRevisionsWithEitherPassword() =>
        Gen.Char.AlphaNumeric.Array[0, LongPassword].Sample(
            static password => OpensModern(false, new(password)) && (!AesGcm.IsSupported || OpensModern(true, new(password))),
            iter: PasswordSamples);

    /// <summary>A short /U entry matches no password in any revision.</summary>
    [Test]
    public void RefusesShortUserEntries() =>
        Gen.Select(Gen.Int[Revision2, Revision3], Gen.Byte.Array[0, ShortEntry]).Sample(
            static (revision, entry) =>
            {
                var dictionary = StandardDictionaries.Legacy(new(), new(revision, ShortKey, true, "u", "o", [1]));
                dictionary.Set(KnownName.U, PdfValue.FromString(entry));
                return Result(dictionary, "u") == PdfSecurityResult.WrongPassword;
            },
            iter: Samples);

    /// <summary>Dictionaries whose version, revision, ciphers or key length the handler does not support are refused before any password is tried.</summary>
    [Test]
    public void RefusesUnsupportedDictionaries() =>
        Gen.Byte.Array[0, Block].Sample(
            static id =>
            {
                foreach (var (expected, dictionary) in UnsupportedDictionaries())
                {
                    if (PdfSecurityHandler.TryCreate(dictionary, id, "u", out var handler) != expected || handler is not null)
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>The key length comes from the crypt filter, the dictionary or the default, in bits or in bytes.</summary>
    [Test]
    public void ReadsTheKeyLengthFromEitherPlace() =>
        Gen.Select(Gen.Int[0, 2], Gen.Bool, Gen.Bool).Sample(
            static (place, bytes, method) =>
            {
                var names = new PdfNameTable();
                var dictionary = StandardDictionaries.Base(Revision4, Revision4);
                var length = bytes ? Block : Block * ByteBits;
                StandardDictionaries.AddFilter(names, dictionary, method ? KnownName.AESV2 : KnownName.V2, place == 0 ? length : 0);
                if (place == 1)
                {
                    dictionary.Set(KnownName.Length, PdfValue.FromInteger(length));
                }

                return PdfSecurityHandler.TryCreate(dictionary, [], "u", out var handler) == PdfSecurityResult.WrongPassword && handler is null;
            },
            iter: Samples);

    /// <summary>The embedded file filter applies only to embedded file streams and only when the dictionary names one.</summary>
    [Test]
    public void AppliesTheEmbeddedFileFilterToEmbeddedFilesOnly() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (named, embedded) =>
            {
                var names = new PdfNameTable();
                var dictionary = StandardDictionaries.Legacy(names, new(Revision4, Block, true, "u", "o", [1]));
                if (named)
                {
                    dictionary.Set(KnownName.EFF, PdfValue.FromName(names.Intern("StdCF"u8)));
                }

                _ = PdfSecurityHandler.TryCreate(dictionary, [1], "u", out var handler);
                using (handler)
                {
                    var stream = new PdfDictionary(null);
                    stream.Set(KnownName.Type, PdfValue.FromName(embedded ? KnownName.EmbeddedFile : KnownName.Catalog));
                    return handler is not null && handler.TryGetEmbeddedFileFilter(stream, out _) == (named && embedded)
                        && handler.EncryptStream(new(1, 0), [1]).Length > Block;
                }
            },
            iter: Samples);

    /// <summary>A file that declares AES-GCM needs the platform's cipher.</summary>
    [Test]
    public void NeedsThePlatformCipherOnlyWhenDeclared() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (declares, supported) =>
            PdfSecurityHandler.CheckPlatform(declares, supported)
                == (declares && !supported ? PdfSecurityResult.UnsupportedCipher : PdfSecurityResult.Success));

    /// <summary>The AES-GCM limits refuse a value over the size limit and a key used too often.</summary>
    [Test]
    public void EnforcesTheGcmLimits() =>
        Gen.Long[0, AesGcmCipher.MaxPlainLength].Sample(static length =>
        {
            AesGcmCipher.RequireWithinSizeLimit(length);
            var counter = 0L;
            AesGcmCipher.RequireEncryptionBudget(ref counter);
            var spent = AesGcmCipher.MaxEncryptions;
            return Refused(() => AesGcmCipher.RequireWithinSizeLimit(AesGcmCipher.MaxPlainLength + 1 + length))
                && Refused(() => AesGcmCipher.RequireEncryptionBudget(ref spent));
        });

    /// <summary>Determines whether a method needs a 32-byte key.</summary>
    /// <param name="method">The method.</param>
    /// <returns>Whether it is AES-256 or AES-GCM.</returns>
    private static bool IsWide(CryptMethod method) => method is CryptMethod.Aes256 or CryptMethod.AesGcm;

    /// <summary>Gets whether an action is refused for security.</summary>
    /// <param name="action">The action.</param>
    /// <returns>Whether it threw a security error.</returns>
    private static bool Refused(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (PdfException exception)
        {
            return exception.Error == PdfError.Security;
        }
    }

    /// <summary>Gets whether a use of a disposed handler is refused.</summary>
    /// <param name="action">The use.</param>
    /// <returns>Whether it threw.</returns>
    private static bool Disposed(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    /// <summary>Gets the /CFM name of a method.</summary>
    /// <param name="method">The method.</param>
    /// <returns>The name; a name the handler does not know for no encryption.</returns>
    private static KnownName FilterNameOf(CryptMethod method) => method switch
    {
        CryptMethod.Rc4 => KnownName.V2,
        CryptMethod.Aes128 => KnownName.AESV2,
        CryptMethod.Aes256 => KnownName.AESV3,
        CryptMethod.AesGcm => KnownName.AESV4,
        _ => KnownName.Identity,
    };

    /// <summary>Checks one modern revision opens with both passwords and refuses wrong passwords and cut entries.</summary>
    /// <param name="gcm">Whether the revision is 7.</param>
    /// <param name="password">The generated part of both passwords.</param>
    /// <returns>Whether it does.</returns>
    private static bool OpensModern(bool gcm, string password)
    {
        var user = $"u{password}";
        var owner = $"o{password}";
        var dictionary = StandardDictionaries.Modern(new(), gcm, user, owner);
        return Opens(dictionary, [], user, PdfSecurityRole.User)
            && Opens(dictionary, [], owner, PdfSecurityRole.Owner)
            && Result(dictionary, "x") == PdfSecurityResult.WrongPassword
            && Result(Changed(dictionary, KnownName.O, Cut(dictionary, KnownName.O)), user) == PdfSecurityResult.WrongPassword
            && Result(Changed(dictionary, KnownName.U, Cut(dictionary, KnownName.U)), user) == PdfSecurityResult.WrongPassword
            && Result(Changed(dictionary, KnownName.OE, Cut(dictionary, KnownName.OE)), owner) == PdfSecurityResult.WrongPassword
            && Result(Changed(dictionary, KnownName.UE, Cut(dictionary, KnownName.UE)), user) == PdfSecurityResult.WrongPassword
            && (!gcm || (Result(Changed(dictionary, KnownName.Perms, Cut(dictionary, KnownName.Perms)), user) == PdfSecurityResult.Damaged
                && Result(Changed(dictionary, KnownName.Perms, PdfValue.FromString(new byte[Block])), user) == PdfSecurityResult.Damaged));
    }

    /// <summary>Determines whether a password opens a dictionary as a role.</summary>
    /// <param name="dictionary">The /Encrypt dictionary.</param>
    /// <param name="id">The first file id.</param>
    /// <param name="password">The password.</param>
    /// <param name="role">The expected role.</param>
    /// <returns>Whether it did.</returns>
    private static bool Opens(PdfDictionary dictionary, byte[] id, string password, PdfSecurityRole role)
    {
        var result = PdfSecurityHandler.TryCreate(dictionary, id, password, out var handler);
        using (handler)
        {
            return result == PdfSecurityResult.Success && handler?.Role == role && handler.Permissions == StandardDictionaries.Permissions;
        }
    }

    /// <summary>Gets the result of opening a dictionary.</summary>
    /// <param name="dictionary">The /Encrypt dictionary.</param>
    /// <param name="password">The password.</param>
    /// <returns>The result.</returns>
    private static PdfSecurityResult Result(PdfDictionary dictionary, string password)
    {
        var result = PdfSecurityHandler.TryCreate(dictionary, [1], password, out var handler);
        handler?.Dispose();
        return result;
    }

    /// <summary>Copies a dictionary with one entry changed.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="key">The entry.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The copy.</returns>
    private static PdfDictionary Changed(PdfDictionary dictionary, KnownName key, PdfValue value)
    {
        var copy = dictionary.Clone();
        copy.Set(key, value);
        return copy;
    }

    /// <summary>Gets a string entry cut to half its length.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="key">The entry.</param>
    /// <returns>The shorter string.</returns>
    private static PdfValue Cut(PdfDictionary dictionary, KnownName key)
    {
        var bytes = dictionary.GetStringBytes(key);
        return PdfValue.FromString(bytes[..(bytes.Length / Version2)].ToArray());
    }

    /// <summary>Makes a dictionary of a version and revision with one crypt filter.</summary>
    /// <param name="version">The /V value.</param>
    /// <param name="revision">The /R value.</param>
    /// <param name="method">The /CFM value.</param>
    /// <param name="length">The key length, in bytes.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Filtered(int version, int revision, KnownName method, int length)
    {
        var names = new PdfNameTable();
        var dictionary = StandardDictionaries.Base(version, revision);
        StandardDictionaries.AddFilter(names, dictionary, method, length);
        return dictionary;
    }

    /// <summary>Lists dictionaries the handler refuses without trying the password, and what it answers.</summary>
    /// <returns>The dictionaries.</returns>
    private static IEnumerable<(PdfSecurityResult Expected, PdfDictionary Dictionary)> UnsupportedDictionaries()
    {
        var other = StandardDictionaries.Base(1, Revision2);
        other.Set(KnownName.Filter, PdfValue.FromName(KnownName.Catalog));
        yield return (PdfSecurityResult.UnsupportedHandler, other);
        yield return (PdfSecurityResult.UnsupportedHandler, StandardDictionaries.Base(1, 1));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision6, Revision8, KnownName.AESV4, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision6, Revision6, KnownName.AESV3, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision5, Revision7, KnownName.AESV4, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision6, Revision7, KnownName.V2, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision5, Revision6, KnownName.V2, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision5, Revision5, KnownName.AESV2, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.AESV4, Block));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.AESV2, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.AESV3, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.V2, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.V2, -1));
        yield return (PdfSecurityResult.UnsupportedHandler, Keyed(Version2, Revision3, -1));
        yield return (PdfSecurityResult.UnsupportedHandler, Keyed(Version2, Revision3, (ShortKey - 1) * ByteBits));
        yield return (PdfSecurityResult.UnsupportedHandler, Keyed(Version2, Revision3, (Block + 1) * ByteBits));
        yield return (PdfSecurityResult.UnsupportedHandler, Mixed(Revision7, Revision6, KnownName.AESV4, KnownName.V2));
        yield return (PdfSecurityResult.UnsupportedHandler, Mixed(Revision7, Revision6, KnownName.V2, KnownName.AESV4));
        yield return (PdfSecurityResult.UnsupportedHandler, Mixed(Revision6, Revision5, KnownName.AESV3, KnownName.V2));
        yield return (PdfSecurityResult.Damaged, Filtered(Revision6, Revision7, KnownName.AESV3, KeyLength));
        yield return (PdfSecurityResult.WrongPassword, Filtered(Revision4, Revision4, KnownName.Identity, Block));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.Identity, Block + 1));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.Identity, KeyLength));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.Identity, ShortKey - 1));
        yield return (PdfSecurityResult.UnsupportedHandler, Filtered(Revision4, Revision4, KnownName.Identity, -1));
        yield return (PdfSecurityResult.WrongPassword, StandardDictionaries.Base(1, Revision3));
        yield return (PdfSecurityResult.WrongPassword, WithBrokenFilter(Revision5, Revision6));
    }

    /// <summary>Makes a revision whose key length comes from /Length, in bits.</summary>
    /// <param name="version">The /V value.</param>
    /// <param name="revision">The /R value.</param>
    /// <param name="bits">The /Length value.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Keyed(int version, int revision, int bits)
    {
        var dictionary = StandardDictionaries.Base(version, revision);
        dictionary.Set(KnownName.Length, PdfValue.FromInteger(bits));
        return dictionary;
    }

    /// <summary>Makes a dictionary with different filters for streams and strings.</summary>
    /// <param name="revision">The /R value.</param>
    /// <param name="version">The /V value.</param>
    /// <param name="streams">The stream method.</param>
    /// <param name="strings">The string method.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Mixed(int revision, int version, KnownName streams, KnownName strings)
    {
        var names = new PdfNameTable();
        var dictionary = StandardDictionaries.Base(version, revision);
        var filters = new PdfDictionary(null);
        filters.Set(names.Intern("A"u8), PdfValue.FromDictionary(Method(streams)));
        filters.Set(names.Intern("B"u8), PdfValue.FromDictionary(Method(strings)));
        dictionary.Set(KnownName.CF, PdfValue.FromDictionary(filters));
        dictionary.Set(KnownName.StmF, PdfValue.FromName(names.Intern("A"u8)));
        dictionary.Set(KnownName.StrF, PdfValue.FromName(names.Intern("B"u8)));
        return dictionary;
    }

    /// <summary>Makes a crypt filter.</summary>
    /// <param name="method">The /CFM value.</param>
    /// <returns>The filter.</returns>
    private static PdfDictionary Method(KnownName method)
    {
        var filter = new PdfDictionary(null);
        filter.Set(KnownName.CFM, PdfValue.FromName(method));
        return filter;
    }

    /// <summary>Makes a dictionary whose /CF holds an entry that is not a dictionary beside a good filter.</summary>
    /// <param name="version">The /V value.</param>
    /// <param name="revision">The /R value.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary WithBrokenFilter(int version, int revision)
    {
        var names = new PdfNameTable();
        var dictionary = Filtered(version, revision, KnownName.AESV3, KeyLength);
        var filters = dictionary.GetDictionary(KnownName.CF)!;
        filters.Set(names.Intern("Broken"u8), PdfValue.FromInteger(1));
        return dictionary;
    }
}
