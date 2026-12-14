// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks save-time declarations, including catalogs edited but not yet committed.</summary>
public sealed class AesGcmExtensionFuzzTests
{
    /// <summary>The file key size in bytes for AES-256.</summary>
    private const int KeyLength = 32;

    /// <summary>The standard security handler revision for AES-GCM.</summary>
    private const int Revision = 7;

    /// <summary>Declaring an extension twice preserves both ordinary catalog entries and other extensions.</summary>
    [Test]
    public void DeclarationPreservesPendingCatalogEdits() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (payload, joined) =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var root = store.Trailer.GetRaw(KnownName.Root).AsReference();
            var original = store.Catalog;
            using var outer = joined ? StoreTransactions.BeginTransaction(store, "Edit catalog") : null;
            var copy = PdfMacExtension.Declare(original, store);
            var key = store.Names.Intern("SampleValue"u8);
            copy.Set(key, PdfValue.FromString(payload));
            StoreEditing.Replace(store, root, PdfValue.FromDictionary(copy));
            AesGcmExtension.EnsureDeclared(store);
            var combined = store.Trailer.GetDictionary(KnownName.Root)!;
            AesGcmExtension.EnsureDeclared(store);
            var retained = ReferenceEquals(combined, store.Trailer.GetDictionary(KnownName.Root))
                && ReferenceEquals(combined, AesGcmExtension.Declare(combined, store))
                && ReferenceEquals(combined, PdfMacExtension.Declare(combined, store))
                && AesGcmExtension.IsDeclared(combined, store.Names) && PdfMacExtension.IsDeclared(combined, store.Names)
                && combined.GetStringBytes(key).SequenceEqual(payload);
            outer?.Commit();
            return retained && StoreTransactions.GetHistory(store).Undo() && !AesGcmExtension.IsDeclared(store.Catalog, store.Names)
                && PdfMacExtension.IsDeclared(store.Catalog, store.Names) == !joined;
        });

    /// <summary>A catalog object that is not a dictionary falls back to the cached catalog, so the declaration is still written.</summary>
    [Test]
    public void AnUnreadableCatalogObjectIsReplaced() =>
        Gen.Int.Sample(static number =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var root = store.Trailer.GetRaw(KnownName.Root).AsReference();
            using var outer = StoreTransactions.BeginTransaction(store, "Break the catalog");
            outer.Replace(root, PdfValue.FromInteger(number));
            AesGcmExtension.EnsureDeclared(store);
            return AesGcmExtension.IsDeclared(store.Trailer.GetDictionary(KnownName.Root)!, store.Names);
        });

    /// <summary>A direct catalog is not replaced, regardless of which extension the security options need.</summary>
    [Test]
    public void DirectRootDoesNotGainAnUndoRecord() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (encrypted, gcm, mac) =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            store.Trailer.Set(KnownName.Root, PdfValue.FromDictionary(store.Catalog));
            if (encrypted)
            {
                var method = gcm ? CryptMethod.AesGcm : CryptMethod.Aes256;
                store.Security = PdfSecurityHandler.CreateNew(new byte[KeyLength], Revision, new(method, method), 0, true, new(store));
                store.Trailer.Set(KnownName.Encrypt, PdfValue.FromDictionary(new(store)));
            }

            if (mac)
            {
                store.Trailer.Set(store.Names.Intern("AuthCode"u8), PdfValue.FromDictionary(new(store)));
            }

            AesGcmExtension.EnsureDeclared(store);
            return AesGcmExtension.IsRequired(store) == (encrypted && gcm) && PdfMacExtension.IsRequired(store) == (encrypted && mac)
                && StoreTransactions.GetHistory(store).UndoCount == 0 && !AesGcmExtension.IsDeclared(store.Catalog, store.Names);
        });
}
