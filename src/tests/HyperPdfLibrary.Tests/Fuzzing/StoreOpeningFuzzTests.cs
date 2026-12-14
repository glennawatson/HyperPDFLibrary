// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks header, root and authentication decisions independently of the encryption provider installed.</summary>
public sealed class StoreOpeningFuzzTests
{
    /// <summary>An unsupported named handler is identified to callers regardless of whether the file has a document ID.</summary>
    [Test]
    public void MissingIdentifierDoesNotHideUnsupportedHandler() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (id, hasId) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            store.XrefState.Trailer = new(store);
            var dictionary = new PdfDictionary(store);
            const string Handler = "VendorSecurity";
            dictionary.Set(KnownName.Filter, PdfValue.FromName(store.Names.Intern(Handler)));
            store.Trailer.Set(KnownName.Encrypt, PdfValue.FromDictionary(dictionary));
            if (hasId)
            {
                store.Trailer.Set(KnownName.ID, PdfValue.FromArray(new(store, [PdfValue.FromString(id)])));
            }

            try
            {
                StoreOpening.Authenticate(store, null, null);
                return false;
            }
            catch (PdfException ex)
            {
                return ex.Error == PdfError.Security && ex.SecurityHandler == Handler;
            }
        });

    /// <summary>Header versions stop at the first non-version byte or the third byte, whichever comes first.</summary>
    [Test]
    public void VersionIsTheLeadingNumericPrefix() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            foreach (var version in new[] { string.Empty, ".", "0", "1.", "1.0", "1.1", "1.2", "1.3", "1.4", "1.5", "1.6", "1.7", "1.8", "2.0", "2.1", "3.0", "..0", "210", "1234" })
            {
                byte[] input = [.. Encoding.ASCII.GetBytes(version), .. bytes];
                var expected = input.Take(StoreOpening.MaxVersionLength).TakeWhile(static b => b == '.' || char.IsAsciiDigit((char)b)).ToArray();
                if (StoreOpening.ReadVersion(input) != Encoding.ASCII.GetString(expected))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>The source overload accepts a prepended prefix and disposes only sources it owns.</summary>
    [Test]
    public void OpeningPrefixedFilesHonoursSourceOwnership() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (length, owned) =>
        {
            var prefix = new byte[length];
            using var source = new MemoryPdfByteSource([.. prefix, .. Pdf20TestPdf.Plain()]);
            using (var store = StoreOpening.OpenWith(source, owned, new()))
            {
                if (store.HeaderOffset != length || !store.Catalog.IsName(KnownName.Type, KnownName.Catalog))
                {
                    return false;
                }
            }

            return source.IsDisposed == owned;
        });

    /// <summary>Direct roots must be dictionaries. A compressed root can be deferred only until its encryption key is available.</summary>
    [Test]
    public void RootChecksRespectEncryption() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (number, encrypted) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var table = store.XrefState;
            if (StoreOpening.RootResolves(store))
            {
                return false;
            }

            var trailer = new PdfDictionary(store);
            table.Trailer = trailer;
            trailer.Set(KnownName.Root, PdfValue.FromDictionary(new(store)));
            if (!StoreOpening.RootResolves(store))
            {
                return false;
            }

            var reference = new PdfObjectId(number + 1, 0);
            table.Set(reference.Number, XrefEntryType.Compressed, reference.Number + 1, 0);
            trailer.Set(KnownName.Root, PdfValue.FromReference(reference));
            if (encrypted)
            {
                trailer.Set(KnownName.Encrypt, PdfValue.FromDictionary(new(store)));
            }

            return StoreOpening.RootResolves(store) == encrypted;
        });

    /// <summary>A strict open rejects a missing cross-reference table before attempting recovery.</summary>
    [Test]
    public void StrictReadRequiresCrossReferences() =>
        Gen.Byte.Sample(static padding =>
        {
            var file = Encoding.ASCII.GetBytes($"%PDF-1.7\n%{padding}\n");
            try
            {
                using var store = StoreOpening.OpenWith(file, new() { Recovery = false });
                return false;
            }
            catch (PdfException ex)
            {
                return ex.Error == PdfError.Format;
            }
        });

    /// <summary>Authentication discards pre-key cache entries and retains an in-range encryption dictionary in the original slot.</summary>
    [Test]
    public void AdoptingKeysKeepsOnlyTheEncryptionDictionary() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (cached, inRange, value) =>
        {
            using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
            var encrypt = new PdfDictionary(store);
            if (cached)
            {
                _ = store.ObjectStreamsState;
            }

            var number = inRange ? 1 : store.CacheState.Length + value;
            store.Trailer.Set(KnownName.Encrypt, PdfValue.FromReference(new(number, 0)));
            StoreOpening.Adopt(store, null, encrypt);
            return inRange ? store.CacheState[number] == encrypt : Array.TrueForAll(store.CacheState, static entry => entry is null);
        });

    /// <summary>Each authentication result gives the caller the corresponding reason and only an unsupported handler carries its filter name.</summary>
    [Test]
    public void AuthenticationErrorsIdentifyTheCause() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (named, suffix) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var dictionary = new PdfDictionary(store);
            var name = $"Handler{suffix:X2}";
            if (named)
            {
                dictionary.Set(KnownName.Filter, PdfValue.FromName(store.Names.Intern(Encoding.ASCII.GetBytes(name))));
            }

            foreach (var result in Enum.GetValues<PdfSecurityResult>())
            {
                var expected = result switch
                {
                    PdfSecurityResult.Success => PdfError.Unknown,
                    PdfSecurityResult.WrongPassword => PdfError.Password,
                    PdfSecurityResult.UnsupportedHandler or PdfSecurityResult.UnsupportedCipher => PdfError.Security,
                    PdfSecurityResult.Damaged => PdfError.Format,
                    _ => PdfError.Certificate,
                };
                try
                {
                    StoreOpening.ThrowIfFailed(store, dictionary, result);
                    if (result != PdfSecurityResult.Success)
                    {
                        return false;
                    }
                }
                catch (PdfException ex)
                {
                    if (ex.Error != expected || ex.SecurityHandler != (named && result == PdfSecurityResult.UnsupportedHandler ? name : null))
                    {
                        return false;
                    }
                }
            }

            return true;
        });
}
