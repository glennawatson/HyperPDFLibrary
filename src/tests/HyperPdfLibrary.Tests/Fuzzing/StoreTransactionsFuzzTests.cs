// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks edit history against the objects and trailer a reader actually sees after each operation.</summary>
public sealed class StoreTransactionsFuzzTests
{
    /// <summary>How many transaction histories to generate.</summary>
    private const int Samples = 20;

    /// <summary>Restoring a captured entry replaces its value, deletion status and free generation independently of previous entries.</summary>
    [Test]
    public void RestoredStateReplacesTheWholeEntry() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (number, preallocate, outside) =>
        {
            foreach (var kind in Enum.GetValues<PdfObjectStateKind>())
            {
                using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
                var slot = outside ? store.CacheState.Length + 1 : 1;
                lock (store.Gate)
                {
                    if (preallocate)
                    {
                        _ = store.EditsState;
                        _ = store.DeletedState.Add(slot);
                        store.FreedGenerationsState[slot] = number;
                    }

                    var generation = outside ? number : -1;
                    var value = kind == PdfObjectStateKind.Edited ? PdfValue.FromInteger(number) : PdfValue.Null;
                    var state = new PdfObjectState(slot, kind, value, generation);
                    StoreTransactions.RestoreLocked(store, state);
                    if (StoreTransactions.CaptureLocked(store, slot) != state)
                    {
                        return false;
                    }
                }
            }

            return true;
        });

    /// <summary>A rejected nested transaction leaves the first transaction active and a missing original object stays null.</summary>
    [Test]
    public void NestedTransactionCannotReplaceItsOwner() =>
        Gen.Byte.Sample(static number =>
        {
            using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
            using var transaction = StoreTransactions.BeginTransaction(store, $"Edit {number}");
            try
            {
                using var nested = StoreTransactions.BeginTransaction(store, "Nested");
                return false;
            }
            catch (InvalidOperationException)
            {
                var missing = store.Size + number;
                store.XrefState.Set(missing, XrefEntryType.InFile, store.Source.Length, 0);
                return StoreTransactions.GetCurrentTransaction(store) == transaction && StoreTransactions.GetOriginal(store, missing).IsNull;
            }
        });

    /// <summary>Applying, undoing and redoing edits restores trailer entries and the ordered set of changed objects together.</summary>
    [Test]
    public void EditHistoryRestoresSnapshots() =>
        Gen.Select(Gen.Int, Gen.Bool).Sample(
            static (value, commit) =>
            {
                using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
                var key = store.Names.Intern("Property"u8);
                var history = StoreTransactions.GetHistory(store);
                var before = store.Size;
                if (StoreEditing.HasEdits(store) || StoreEditing.GetEditedObjects(store, out var originalSize).Length != 0 || originalSize != before)
                {
                    return false;
                }

                using var transaction = StoreTransactions.BeginTransaction(store, "Change property");
                var id = StoreEditing.Add(store, PdfValue.FromInteger(0));
                StoreEditing.Replace(store, id, PdfValue.FromInteger(value));
                transaction.SetTrailerEntry(key, PdfValue.FromReference(id));
                if (StoreTransactions.GetCurrentTransaction(store) != transaction || store.Trailer.GetInteger(key) != value)
                {
                    return false;
                }

                if (!commit)
                {
                    transaction.Rollback();

                    // The rolled-back object is gone, but its number stays reserved so stale references cannot alias a later add.
                    return !store.Trailer.ContainsKey(key) && !StoreEditing.HasEdits(store) && StoreReading.Resolve(store, PdfValue.FromReference(id)).IsNull
                        && store.Size == before + 1 && !history.Undo() && StoreEditing.Add(store, PdfValue.FromInteger(value)).Number == id.Number + 1;
                }

                transaction.Commit();
                var snapshot = StoreEditing.GetEditedObjects(store, out var after);
                if (snapshot.Single() != new PdfEditedObject(id.Number, PdfValue.FromInteger(value), false, id.Generation)
                    || after != store.Size || !StoreEditing.GetEditedNumbers(store).AsSpan().SequenceEqual([id.Number]))
                {
                    return false;
                }

                return history.Undo() && !store.Trailer.ContainsKey(key) && !StoreEditing.HasEdits(store)
                    && history.Redo() && store.Trailer.GetInteger(key) == value && StoreTransactions.GetHistory(store) == history
                    && StoreTransactions.GetCurrentTransaction(store) is null;
            },
            iter: Samples);

    /// <summary>Deleting a stored object advances the generation once, even across repeated deletion, replacement and rollback.</summary>
    [Test]
    public void DeletionAndReusePreserveGenerations() =>
        Gen.Byte.Sample(
            static value =>
            {
                using var store = StoreOpening.Open(Pdf20TestPdf.Plain(), null);
                var id = store.Trailer.GetRaw(KnownName.Root).AsReference();
                var original = StoreTransactions.GetOriginal(store, id.Number);
                StoreEditing.Delete(store, id);
                StoreEditing.Delete(store, id);
                var freed = StoreEditing.GetGeneration(store, id.Number);
                if (freed != id.Generation + 1 || !StoreEditing.GetEditedObjects(store, out _).Single().Deleted)
                {
                    return false;
                }

                using var transaction = StoreTransactions.BeginTransaction(store, "Reuse");
                StoreEditing.Replace(store, new(id.Number, freed), PdfValue.FromInteger(value));
                transaction.Rollback();
                return StoreEditing.GetEditedObjects(store, out _).Single() == new PdfEditedObject(id.Number, default, true, freed)
                    && original.Kind == PdfKind.Dictionary && StoreTransactions.GetOriginal(store, 0).IsNull;
            },
            iter: Samples);
}
