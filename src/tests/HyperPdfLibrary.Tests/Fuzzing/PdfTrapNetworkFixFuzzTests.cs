// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the network fix writes direct arrays and arrays that have their own object.</summary>
public sealed class PdfTrapNetworkFixFuzzTests
{
    /// <summary>A repair needs a writable annotation array or a live page object; a deleted page must not be recreated.</summary>
    [Test]
    public void OnlyUpdatesAnExistingPageOrArray() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (separate, remove, deleted) =>
        {
            using var document = PdfDocumentReader.Open(TrapNetworkPdf.Build(TrapNetworkPdf.Versioned), null);
            var store = document.Objects;
            using var budget = FuzzInputs.Budget();
            var page = PdfTrapNetworkPages.Find(store, budget.Token)!.Single();
            var entries = new PdfArray(store);
            entries.Add(PdfValue.FromDictionary(page.Network));
            var pageDictionary = page.Page.Clone();
            var array = PdfValue.FromArray(entries);
            var id = separate ? StoreEditing.Add(store, array) : default;
            pageDictionary.Set(KnownName.Annots, separate ? PdfValue.FromReference(id) : array);
            StoreEditing.Replace(store, page.Id, PdfValue.FromDictionary(pageDictionary));
            var snapshot = page with
            {
                Page = pageDictionary,
                Annotations = entries,
                NetworkIndex = 0,
                Id = deleted || separate || remove ? page.Id : default,
            };
            using var edit = PdfDocumentEditing.BeginEdit(document, "Apply page traps");
            if (deleted)
            {
                edit.Delete(page.Id);
            }

            var problems = remove ? PdfTrapNetworkProblems.ContentChanged : PdfTrapNetworkProblems.WrongFlags;
            var action = PdfTrapNetworkFix.Apply(edit, snapshot, new(problems, true));
            edit.Commit();
            var current = StoreReading.GetDictionary(store, page.Id);
            if (deleted != (current is null))
            {
                return false;
            }

            if (!separate && (deleted || !snapshot.Id.IsValid))
            {
                return action == PdfTrapNetworkAction.Unchanged;
            }

            var annotations = separate ? StoreReading.GetObject(store, id).AsArray() : current?.GetArray(KnownName.Annots);
            return remove
                ? action == PdfTrapNetworkAction.Removed && (annotations?.Count ?? 0) == 0
                : action == PdfTrapNetworkAction.Repaired && annotations?.Count == 1;
        });
}
