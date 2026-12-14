// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the edit snapshot through new, replaced, deleted and unchanged object states.</summary>
public sealed class StoreEditingFuzzTests
{
    /// <summary>Deleting an object that exists only in the edit layer leaves neither a changed value nor a pending free entry.</summary>
    [Test]
    public void DeletingFirstAdditionRemovesItsOnlyEdit() =>
        Gen.Int.Sample(static number =>
        {
            using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
            var id = StoreEditing.Add(store, PdfValue.FromInteger(number));
            if (!StoreEditing.HasEdits(store))
            {
                return false;
            }

            StoreEditing.Delete(store, id);
            return !StoreEditing.HasEdits(store) && StoreEditing.GetEditedNumbers(store).Length == 0;
        });

    /// <summary>A restored free generation in the edit layer remains authoritative when the underlying table has no in-use entry for its number.</summary>
    [Test]
    public void RestoredGenerationIsAdvancedOnlyOnce() =>
        Gen.Byte.Sample(static generation =>
        {
            using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
            var id = new PdfObjectId(store.Size + 1, 0);
            store.FreedGenerationsState[id.Number] = generation;
            StoreEditing.Delete(store, id);
            if (!StoreEditing.HasEdits(store) || StoreEditing.GetGeneration(store, id.Number) != generation + 1)
            {
                return false;
            }

            StoreEditing.Delete(store, id);
            StoreEditing.ClearEdits(store);
            return !StoreEditing.HasEdits(store) && StoreEditing.GetGeneration(store, id.Number) == 0;
        });

    /// <summary>Deleting a new object cancels its edit; deleting an existing one advances its generation exactly once.</summary>
    [Test]
    public void SnapshotReflectsPendingChanges() =>
        Gen.Select(Gen.Int, Gen.Bool).Sample(static (value, trailerChanged) =>
        {
            using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
            StoreEditing.ClearEdits(store);
            store.TrailerEditedState = trailerChanged;
            if (StoreEditing.HasEdits(store) || StoreEditing.HasChanges(store) != trailerChanged || StoreEditing.GetEditedNumbers(store).Length != 0)
            {
                return false;
            }

            var root = store.Trailer.GetRaw(KnownName.Root).AsReference();
            StoreEditing.Delete(store, root);
            StoreEditing.Delete(store, root);
            if (!StoreEditing.HasEdits(store) || !StoreEditing.HasChanges(store) || !StoreEditing.GetEditedNumbers(store).SequenceEqual([root.Number]))
            {
                return false;
            }

            var added = StoreEditing.Add(store, PdfValue.FromInteger(value));
            StoreEditing.Delete(store, added);
            var edited = StoreEditing.GetEditedObjects(store, out var size);
            var removed = new PdfEditedObject(root.Number, default, true, root.Generation + 1);
            if (!edited.SequenceEqual([removed]) || size != added.Number + 1)
            {
                return false;
            }

            StoreEditing.ClearEdits(store);
            return !StoreEditing.HasEdits(store) && !StoreEditing.HasChanges(store) && StoreEditing.GetEditedNumbers(store).Length == 0
                && StoreEditing.GetGeneration(store, root.Number) == root.Generation;
        });
}
