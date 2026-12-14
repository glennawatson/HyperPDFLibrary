// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks revision classifications using two independent object stores and name tables.</summary>
public sealed class PdfRevisionContainersFuzzTests
{
    /// <summary>Catalog keys keep their roles whether added, updated or removed.</summary>
    [Test]
    public void CatalogRolesFollowKeySpellings() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (remove, number) =>
        {
            using var current = Store();
            using var signed = Store();
            var state = State(current, signed);
            var before = new PdfDictionary(signed);
            var now = new PdfDictionary(current);
            foreach (var key in new[] { KnownName.DSS, KnownName.AcroForm, KnownName.Metadata, KnownName.Version, KnownName.Pages, KnownName.Lang })
            {
                var kind = key switch
                {
                    KnownName.DSS => PdfModificationKinds.SecurityStore,
                    KnownName.AcroForm => PdfModificationKinds.FormFill,
                    KnownName.Version or KnownName.Metadata => PdfModificationKinds.Metadata,
                    KnownName.Pages => PdfModificationKinds.Pages,
                    _ => PdfModificationKinds.Other,
                };
                var edited = remove ? before : now;
                edited.Set(key, PdfValue.FromInteger(number));
                if (PdfRevisionContainers.ClassifyCatalog(state, now, before) != kind)
                {
                    return false;
                }

                _ = edited.Remove(key);
            }

            return PdfRevisionContainers.ClassifyCatalog(state, now, before) == PdfModificationKinds.Other
                && PdfRevisionContainers.ClassifyCatalog(state, null, before) == PdfModificationKinds.Other
                && PdfRevisionContainers.ClassifyCatalog(state, now, null) == PdfModificationKinds.Other;
        });

    /// <summary>Only adding extension entries counts as adding validation data; dropping or altering a declaration is metadata.</summary>
    [Test]
    public void ExistingExtensionsMustBeUnchanged() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (existing, retained, same, value) =>
        {
            using var current = Store();
            using var signed = Store();
            var state = State(current, signed);
            var before = existing ? new PdfDictionary(signed) : null;
            var now = retained ? new PdfDictionary(current) : null;
            before?.Set(KnownName.Type, PdfValue.FromInteger(value));
            now?.Set(KnownName.Type, PdfValue.FromInteger(same ? value : value + 1));
            now?.Set(KnownName.Version, PdfValue.FromInteger(1));
            var expected = retained && (!existing || same);
            if (PdfRevisionContainers.CatalogKeyKind(state, "Extensions"u8, now, before) != (expected ? PdfModificationKinds.SecurityStore : PdfModificationKinds.Metadata))
            {
                return false;
            }

            _ = now?.Remove(KnownName.Type);
            return PdfRevisionContainers.ExtensionsOnlyAdded(state, now, before) == (!existing && retained);
        });

    /// <summary>Reference differences ignore direct items and unchanged references, and resolve added and removed items in the correct revision.</summary>
    [Test]
    public void AddedAndRemovedReferencesUseTheirOwnStore() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (added, removed, scalar) =>
        {
            using var current = Store();
            using var signed = Store();
            var state = State(current, signed);
            var now = new PdfArray(current);
            var before = new PdfArray(signed);
            now.Add(PdfValue.FromInteger(scalar));
            before.Add(PdfValue.FromInteger(scalar));
            var common = PdfValue.FromReference(new(1, 0));
            now.Add(common);
            before.Add(common);
            if (added)
            {
                var annotation = new PdfDictionary(current);
                annotation.Set(KnownName.Type, PdfValue.FromName(KnownName.Annot));
                now.Add(PdfValue.FromReference(StoreEditing.Add(current, PdfValue.FromDictionary(annotation))));
            }

            if (removed)
            {
                var field = new PdfDictionary(signed);
                field.Set(KnownName.FT, PdfValue.FromName(KnownName.Tx));
                _ = StoreEditing.Add(signed, PdfValue.Null);
                before.Add(PdfValue.FromReference(StoreEditing.Add(signed, PdfValue.FromDictionary(field))));
            }

            var expected = (added ? PdfModificationKinds.Annotation : PdfModificationKinds.None) | (removed ? PdfModificationKinds.FormFill : PdfModificationKinds.None);
            return PdfRevisionContainers.ReferenceDifference(state, now, before) == expected;
        });

    /// <summary>Field additions, signature flags and independent changes to form settings retain their distinct roles.</summary>
    [Test]
    public void SigningDoesNotHideOtherFormChanges() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (signature, changeSettings, flags) =>
        {
            using var current = Store();
            using var signed = Store();
            var state = State(current, signed);
            var now = new PdfDictionary(current);
            var before = new PdfDictionary(signed);
            var field = new PdfDictionary(current);
            field.Set(KnownName.FT, PdfValue.FromName(signature ? KnownName.Sig : KnownName.Tx));
            var id = StoreEditing.Add(current, PdfValue.FromDictionary(field));
            now.Set(KnownName.Fields, PdfValue.FromArray(new(current, [PdfValue.FromReference(id)])));
            now.Set(KnownName.SigFlags, PdfValue.FromInteger(flags));
            before.Set(KnownName.SigFlags, PdfValue.FromInteger(flags + 1));
            if (changeSettings)
            {
                before.Set(KnownName.NeedAppearances, PdfValue.FromBoolean(true));
            }

            var expected = signature ? PdfModificationKinds.Signature : PdfModificationKinds.FormFill;
            if (changeSettings)
            {
                expected |= PdfModificationKinds.FormFill;
            }

            return PdfRevisionContainers.ClassifyAcroForm(state, now, before) == expected;
        });

    /// <summary>A page change is annotations only unless something else differs, and an unchanged form is still a form change.</summary>
    [Test]
    public void UnrecognisedDifferencesKeepTheirContainerKind() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (addField, rotate, value) =>
        {
            using var current = Store();
            using var signed = Store();
            var state = State(current, signed);
            var now = new PdfDictionary(current);
            var before = new PdfDictionary(signed);
            var annotations = new PdfArray(current, [PdfValue.FromInteger(value)]);
            now.Set(KnownName.Annots, PdfValue.FromArray(annotations));
            if (addField)
            {
                var field = new PdfDictionary(current);
                field.Set(KnownName.FT, PdfValue.FromName(KnownName.Tx));
                annotations.Add(PdfValue.FromReference(StoreEditing.Add(current, PdfValue.FromDictionary(field))));
            }

            if (rotate)
            {
                now.Set(KnownName.Rotate, PdfValue.FromInteger(value));
            }

            var changed = addField ? PdfModificationKinds.FormFill : PdfModificationKinds.Annotation;
            var page = PdfRevisionContainers.ClassifyPage(state, now, before) == (rotate ? PdfModificationKinds.Pages : changed);
            return page && PdfRevisionContainers.ClassifyAcroForm(state, new(current), new(signed)) == PdfModificationKinds.FormFill
                && PdfRevisionContainers.CatalogKeyKind(state, "Unregistered"u8, now, before) == PdfModificationKinds.Other;
        });

    /// <summary>Creates an independent store with object one held for a common reference.</summary>
    /// <returns>The store.</returns>
    private static PdfObjectStore Store()
    {
        var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new()) { NextNumberState = 1 };
        _ = StoreEditing.Add(store, PdfValue.FromBoolean(true));
        return store;
    }

    /// <summary>Pairs the object stores for classification without any special object numbers.</summary>
    /// <param name="current">The latest definitions.</param>
    /// <param name="signed">The earlier definitions.</param>
    /// <returns>The comparison state.</returns>
    private static PdfRevisionComparison State(PdfObjectStore current, PdfObjectStore signed) => new(current, signed, new(current.Names, signed.Names), -1, -1, -1, null, CancellationToken.None);
}
