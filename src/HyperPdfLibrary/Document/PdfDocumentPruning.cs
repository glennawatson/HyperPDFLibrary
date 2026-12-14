// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Document;

/// <summary>Prunes unused document objects.</summary>
public static class PdfDocumentPruning
{
    /// <summary>Gets the entries of a name tree leaf per pair.</summary>
    private const int NamePairLength = 2;

    /// <summary>Removes the outline entries and named destinations that lead to deleted pages.</summary>
    /// <param name="document">The document.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="deleted">The object numbers of the deleted pages.</param>
    internal static void PruneDestinations(PdfDocument document, PdfEditTransaction transaction, HashSet<int> deleted)
    {
        PdfDocumentPruning.PruneOutline(document, transaction, deleted);
        PdfDocumentPruning.PruneDestsDictionary(document, transaction, deleted);
        PdfDocumentPruning.PruneDestsTree(document, transaction, deleted);
    }

    /// <summary>Points a sibling's /Prev or /Next at another entry, or removes the link.</summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="id">The sibling, or an invalid id for none.</param>
    /// <param name="key">/Prev or /Next.</param>
    /// <param name="value">The new target, or null.</param>
    private static void SetLink(PdfEditTransaction transaction, PdfObjectId id, KnownName key, PdfValue value)
    {
        if (!id.IsValid || transaction.CloneDictionary(id) is not { } sibling)
        {
            return;
        }

        PdfDocumentPruning.SetOrRemove(sibling, key, value);
        transaction.Replace(id, PdfValue.FromDictionary(sibling));
    }

    /// <summary>Sets a key, or removes it for a null value.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    private static void SetOrRemove(PdfDictionary dictionary, PdfName key, PdfValue value)
    {
        if (value.IsNull)
        {
            _ = dictionary.Remove(key);
            return;
        }

        dictionary.Set(key, value);
    }

    /// <summary>
    /// Lowers the visible-descendant counts after one entry is removed: each open ancestor loses one and passes the change
    /// up; the first closed ancestor loses one from its hidden count and stops it.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="id">The removed entry's parent.</param>
    private static void ReduceOpenCounts(PdfEditTransaction transaction, PdfObjectId id)
    {
        for (var depth = 0; id.IsValid && depth < PdfDocumentNavigation.MaxOutlineDepth; depth++)
        {
            var node = transaction.CloneDictionary(id);
            var count = node?.GetInt32(KnownName.Count) ?? 0;
            if (node is null || count == 0)
            {
                return;
            }

            var reduced = count > 0 ? count - 1 : count + 1;
            PdfDocumentPruning.SetOrRemove(node, KnownName.Count, reduced == 0 ? default : PdfValue.FromInteger(reduced));
            transaction.Replace(id, PdfValue.FromDictionary(node));
            if (count < 0)
            {
                return;
            }

            id = node.GetRaw(KnownName.Parent).AsReference();
        }
    }

    /// <summary>Determines whether a destination leads to a deleted page.</summary>
    /// <param name="document">The document.</param>
    /// <param name="destination">The destination: an array, a name, a string or a dictionary holding /D.</param>
    /// <param name="deleted">The object numbers of the deleted pages.</param>
    /// <param name="followNames">Whether to look names up in the named destinations.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool LeadsToDeleted(PdfDocument document, PdfValue destination, HashSet<int> deleted, bool followNames)
    {
        var value = StoreReading.Resolve(document.Objects, destination);
        if (followNames && value.Kind is PdfKind.Name or PdfKind.String)
        {
            value = PdfDocumentNavigation.FindNamedDestination(document, value);
        }

        if (value.AsDictionary() is { } wrapped)
        {
            value = wrapped.Get(KnownName.D);
        }

        var page = value.AsArray()?.GetRaw(0) ?? default;
        return page.IsReference && deleted.Contains(page.AsReference().Number);
    }

    /// <summary>Determines whether an outline entry leads to a deleted page, by /Dest or a go-to action.</summary>
    /// <param name="document">The document.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="deleted">The object numbers of the deleted pages.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool EntryLeadsToDeleted(PdfDocument document, PdfDictionary entry, HashSet<int> deleted)
    {
        if (PdfDocumentPruning.LeadsToDeleted(document, entry.GetRaw(KnownName.Dest), deleted, true))
        {
            return true;
        }

        return entry.GetDictionary(KnownName.A) is { } action && action.IsName(KnownName.S, KnownName.GoTo) && PdfDocumentPruning.LeadsToDeleted(document, action.GetRaw(KnownName.D), deleted, true);
    }

    /// <summary>Walks the outline and sorts the entries that lead to deleted pages.</summary>
    /// <param name="document">The document.</param>
    /// <param name="deleted">The object numbers of the deleted pages.</param>
    /// <param name="strip">Receives entries with children, which keep their place but lose their destination.</param>
    /// <param name="unlink">Receives leaf entries, which are removed.</param>
    private static void FindOutlineEntries(PdfDocument document, HashSet<int> deleted, List<PdfObjectId> strip, List<PdfObjectId> unlink)
    {
        var visited = new HashSet<int>();
        var pending = new Stack<OutlineVisit>();
        pending.Push(new(document.Catalog.GetDictionary(KnownName.Outlines)?.GetRaw(KnownName.First) ?? default, 0));
        var budget = PdfDocumentNavigation.MaxOutlineEntries;
        while (budget > 0 && pending.TryPop(out var visit))
        {
            if (PdfDocumentPruning.ReadOutlineEntry(document, visit, visited) is not { } entry)
            {
                continue;
            }

            budget--;
            var first = entry.GetRaw(KnownName.First);
            if (PdfDocumentPruning.EntryLeadsToDeleted(document, entry, deleted))
            {
                (first.IsReference ? strip : unlink).Add(visit.Entry.AsReference());
            }

            pending.Push(new(entry.GetRaw(KnownName.Next), visit.Depth));
            pending.Push(new(first, visit.Depth + 1));
        }
    }

    /// <summary>Reads an outline entry reached by reference, once, within the depth limit.</summary>
    /// <param name="document">The document.</param>
    /// <param name="visit">The entry as reached.</param>
    /// <param name="visited">The entries already read.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    private static PdfDictionary? ReadOutlineEntry(PdfDocument document, in OutlineVisit visit, HashSet<int> visited)
    {
        var id = visit.Entry.AsReference();
        return id.IsValid && visit.Depth < PdfDocumentNavigation.MaxOutlineDepth && visited.Add(id.Number) ? StoreReading.GetDictionary(document.Objects, id) : null;
    }

    /// <summary>Finds and fixes outline entries that lead to deleted pages.</summary>
    /// <param name="document">The document.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="deleted">The object numbers of the deleted pages.</param>
    private static void PruneOutline(PdfDocument document, PdfEditTransaction transaction, HashSet<int> deleted)
    {
        var strip = new List<PdfObjectId>();
        var unlink = new List<PdfObjectId>();
        PdfDocumentPruning.FindOutlineEntries(document, deleted, strip, unlink);
        foreach (var id in strip)
        {
            var copy = transaction.RequireClone(id);
            _ = copy.Remove(KnownName.Dest);
            _ = copy.Remove(KnownName.A);
            transaction.Replace(id, PdfValue.FromDictionary(copy));
        }

        foreach (var id in unlink)
        {
            PdfDocumentPruning.UnlinkOutlineEntry(document, transaction, id);
        }
    }

    /// <summary>Unlinks a leaf outline entry from its siblings and parent, then deletes it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="id">The entry.</param>
    private static void UnlinkOutlineEntry(PdfDocument document, PdfEditTransaction transaction, PdfObjectId id)
    {
        // Every entry unlinked was read as a dictionary, and is unlinked once; pruning writes only dictionaries over objects.
        var entry = Required.Value(StoreReading.GetDictionary(document.Objects, id));
        var previous = entry.GetRaw(KnownName.Prev);
        var next = entry.GetRaw(KnownName.Next);
        PdfDocumentPruning.SetLink(transaction, previous.AsReference(), KnownName.Next, next);
        PdfDocumentPruning.SetLink(transaction, next.AsReference(), KnownName.Prev, previous);
        var parentId = entry.GetRaw(KnownName.Parent).AsReference();
        if (transaction.CloneDictionary(parentId) is { } parent)
        {
            if (parent.GetRaw(KnownName.First).AsReference().Number == id.Number)
            {
                PdfDocumentPruning.SetOrRemove(parent, KnownName.First, next);
            }

            if (parent.GetRaw(KnownName.Last).AsReference().Number == id.Number)
            {
                PdfDocumentPruning.SetOrRemove(parent, KnownName.Last, previous);
            }

            transaction.Replace(parentId, PdfValue.FromDictionary(parent));
            PdfDocumentPruning.ReduceOpenCounts(transaction, parentId);
        }

        transaction.Delete(id);
    }

    /// <summary>Removes entries of the catalog's /Dests dictionary that lead to deleted pages.</summary>
    /// <param name="document">The document.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="deleted">The object numbers of the deleted pages.</param>
    private static void PruneDestsDictionary(PdfDocument document, PdfEditTransaction transaction, HashSet<int> deleted)
    {
        var raw = document.Catalog.GetRaw(KnownName.Dests);
        if (StoreReading.Resolve(document.Objects, raw).AsDictionary() is not { } dests)
        {
            return;
        }

        var copy = new PdfDictionary(document.Objects, dests.Count);
        for (var i = 0; i < dests.Count; i++)
        {
            if (!PdfDocumentPruning.LeadsToDeleted(document, dests.GetValueAt(i), deleted, false))
            {
                copy.Add(dests.GetKeyAt(i), dests.GetValueAt(i));
            }
        }

        if (copy.Count == dests.Count)
        {
            return;
        }

        if (raw.IsReference)
        {
            transaction.Replace(raw.AsReference(), PdfValue.FromDictionary(copy));
            return;
        }

        var catalog = document.Catalog.Clone();
        catalog.Set(KnownName.Dests, PdfValue.FromDictionary(copy));
        PdfPageTreeWriter.ReplaceCatalog(transaction, document.Objects, catalog);
    }

    /// <summary>Removes entries of the /Names /Dests name tree that lead to deleted pages.</summary>
    /// <param name="document">The document.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="deleted">The object numbers of the deleted pages.</param>
    private static void PruneDestsTree(PdfDocument document, PdfEditTransaction transaction, HashSet<int> deleted)
    {
        var root = document.Catalog.GetDictionary(KnownName.Names)?.GetDictionary(KnownName.Dests);
        if (root is null)
        {
            return;
        }

        var kept = new List<NameTreeEntry>();
        var removed = false;
        var visited = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<PdfDictionary>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (!visited.Add(node))
            {
                continue;
            }

            removed |= CollectSurvivors(document, node.GetArray(KnownName.Names), deleted, kept);
            var kids = node.GetArray(KnownName.Kids);
            for (var i = (kids?.Count ?? 0) - 1; i >= 0; i--)
            {
                if (Required.Value(kids).GetDictionary(i) is { } child)
                {
                    pending.Push(child);
                }
            }
        }

        if (!removed)
        {
            return;
        }

        // The deletion can change limits at every level and can empty a child altogether.
        var edits = new PdfObjectEdits(transaction, document.Objects);
        PdfNameTreeEditing.ReplaceEntries(edits, KnownName.Dests, kept, CancellationToken.None);
        edits.Flush();
    }

    /// <summary>Collects the pairs in a leaf whose destination survives the deletion.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pairs">The leaf's names and destinations.</param>
    /// <param name="deleted">The object numbers of the deleted pages.</param>
    /// <param name="kept">Receives names and their original, unresolved destination values.</param>
    /// <returns>Whether a destination was removed.</returns>
    private static bool CollectSurvivors(PdfDocument document, PdfArray? pairs, HashSet<int> deleted, List<NameTreeEntry> kept)
    {
        var removed = false;
        for (var i = 0; pairs is not null && i + 1 < pairs.Count; i += NamePairLength)
        {
            if (PdfDocumentPruning.LeadsToDeleted(document, pairs.GetRaw(i + 1), deleted, false))
            {
                removed = true;
                continue;
            }

            kept.Add(new(pairs.Get(i), pairs.GetRaw(i + 1)));
        }

        return removed;
    }

    /// <summary>An outline entry or name tree node waiting to be visited.</summary>
    /// <param name="Entry">The entry as stored, usually a reference.</param>
    /// <param name="Depth">Its depth.</param>
    private readonly record struct OutlineVisit(PdfValue Entry, int Depth);
}
