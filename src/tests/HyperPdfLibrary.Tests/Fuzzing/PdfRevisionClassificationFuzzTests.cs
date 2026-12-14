// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks revision categories against the types of independently constructed PDF objects.</summary>
public sealed class PdfRevisionClassificationFuzzTests
{
    /// <summary>A stream's role is the same whether its definition is new or removed.</summary>
    [Test]
    public void StreamRolesSurviveRemoval() =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf(KnownName.XRef, KnownName.ObjStm, KnownName.Metadata, KnownName.XObject), Gen.Bool).Sample(static (bytes, type, removed) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var state = new PdfRevisionComparison(store, store, new(store.Names, store.Names), -1, -1, -1, null, CancellationToken.None);
            var dictionary = new PdfDictionary(store);
            dictionary.Set(KnownName.Type, PdfValue.FromName(type));
            var value = PdfValue.FromStream(new(dictionary, bytes));
            var change = PdfRevisionClassification.Classify(state, 1, removed ? default : value, removed ? value : default);
            PdfModificationKinds? expected = type switch
            {
                KnownName.Metadata => PdfModificationKinds.Metadata,
                KnownName.XObject => null,
                _ => PdfModificationKinds.None,
            };
            return change?.Kind == expected;
        });

    /// <summary>New objects of known types, including the indirect info and form dictionaries, have distinct roles.</summary>
    [Test]
    public void NewDictionaryRoleMatchesItsType() =>
        Gen.Select(Gen.Byte, Gen.OneOf("Sig", "DocTimeStamp", "Page", "Pages", "Annot", "Info", "AcroForm", "Resource")).Sample(static (number, spelling) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            var info = spelling == "Info" ? number : -1;
            var form = spelling == "AcroForm" ? number : -1;
            var state = new PdfRevisionComparison(store, store, new(store.Names, store.Names), -1, info, form, null, CancellationToken.None);
            var dictionary = new PdfDictionary(store);
            dictionary.Set(KnownName.Type, PdfValue.FromName(store.Names.Intern(spelling)));
            var change = PdfRevisionClassification.Classify(state, number, PdfValue.FromDictionary(dictionary), default);
            return change?.Kind == Role(spelling);
        });

    /// <summary>Arrays acquire a change kind from the objects that enter or leave them.</summary>
    [Test]
    public void ArrayRoleFollowsChangedReferences() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (number, include, remove) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new()) { NextNumberState = 1 };
            var state = new PdfRevisionComparison(store, store, new(store.Names, store.Names), -1, -1, -1, null, CancellationToken.None);
            var target = new PdfDictionary(store);
            target.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
            var id = StoreEditing.Add(store, PdfValue.FromDictionary(target));
            var array = PdfValue.FromArray(new(store, [include ? PdfValue.FromReference(id) : PdfValue.FromInteger(number)]));
            var change = PdfRevisionClassification.Classify(state, 0, remove ? default : array, remove ? array : default);
            return change?.Kind == (include ? PdfModificationKinds.Pages : null);
        });

    /// <summary>Gets the expected change kind for a fresh dictionary.</summary>
    /// <param name="spelling">Its role in the document.</param>
    /// <returns>The expected role, or null for an ordinary resource.</returns>
    private static PdfModificationKinds? Role(string spelling) => spelling switch
    {
        "Sig" => PdfModificationKinds.Signature,
        "DocTimeStamp" => PdfModificationKinds.SecurityStore,
        "Page" or "Pages" => PdfModificationKinds.Pages,
        "Annot" => PdfModificationKinds.Annotation,
        "Info" => PdfModificationKinds.Metadata,
        "AcroForm" => PdfModificationKinds.FormFill,
        _ => null,
    };
}
