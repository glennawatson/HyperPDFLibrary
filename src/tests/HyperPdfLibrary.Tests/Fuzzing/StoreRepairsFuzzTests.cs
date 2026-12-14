// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks recovery when the trailer and the cross-reference entries give different accounts of the file.</summary>
public sealed class StoreRepairsFuzzTests
{
    /// <summary>A catalog found during scanning is preferred to a synthetic catalog over a newer page tree.</summary>
    [Test]
    public void ExistingCatalogWinsOverStandalonePages() =>
        Gen.Byte.Sample(static count =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new());
            store.XrefState.Trailer = new(store);
            store.NextNumberState = 1;
            var catalog = new PdfDictionary(store);
            catalog.Set(KnownName.Type, PdfValue.FromName(KnownName.Catalog));
            var id = StoreEditing.Add(store, PdfValue.FromDictionary(catalog));
            var pages = new PdfDictionary(store);
            pages.Set(KnownName.Type, PdfValue.FromName(KnownName.Pages));
            pages.Set(KnownName.Count, PdfValue.FromInteger(count));
            _ = StoreEditing.Add(store, PdfValue.FromDictionary(pages));
            return ReferenceEquals(StoreRepairs.FindCatalog(store), catalog) && store.Trailer.GetRaw(KnownName.Root).AsReference() == id;
        });

    /// <summary>Scanning a file without a trailer preserves the existing trailer and recovers the object's real offset.</summary>
    [Test]
    public void RebuildRetainsTrailerAndLocatesTheObject() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (prefix, cache) =>
        {
            var text = $"{new string(' ', prefix)}1 0 obj 1 endobj";
            using var store = new PdfObjectStore(new MemoryPdfByteSource(Encoding.ASCII.GetBytes(text)), true, new());
            var trailer = new PdfDictionary(store);
            store.XrefState.Trailer = trailer;
            if (cache)
            {
                _ = store.ObjectStreamsState;
            }

            if (StoreRepairs.HasRepairs(store) || StoreRepairs.GetDiagnostics(store).Length != 0)
            {
                return false;
            }

            _ = StoreExtents.SortedOffsets(store, store.XrefState);
            StoreRepairs.Repair(store);
            StoreRepairs.IndexCompressedAfterAuthentication(store);
            return StoreRepairs.HasRepairs(store) && store.Trailer == trailer && store.RepairTriedState
                && StoreExtents.SortedOffsets(store, store.XrefState).SequenceEqual([(long)prefix])
                && StoreRepairs.GetEntryType(store, 1) == XrefEntryType.InFile && StoreRepairs.GetEntryLocation(store, 1) == prefix
                && StoreRepairs.GetEntryType(store, -1) == XrefEntryType.Free && StoreRepairs.GetEntryLocation(store, store.Size) == -1;
        });

    /// <summary>When no catalog survives, only parentless page trees qualify, and the last qualifying tree wins.</summary>
    [Test]
    public void CatalogUsesNewestIndependentPageTree() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (recover, count) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new()) { Context = PdfOpenContext.Create(new() { Recovery = recover }) };
            store.XrefState.Trailer = new(store);
            store.NextNumberState = 1;
            var tree = new PdfDictionary(store);
            tree.Set(KnownName.Type, PdfValue.FromName(KnownName.Pages));
            tree.Set(KnownName.Count, PdfValue.FromInteger(count));
            _ = StoreEditing.Add(store, PdfValue.FromDictionary(tree));
            var newest = StoreEditing.Add(store, PdfValue.FromDictionary(tree));
            var child = new PdfDictionary(store);
            child.Set(KnownName.Type, PdfValue.FromName(KnownName.Pages));
            child.Set(KnownName.Parent, PdfValue.FromReference(newest));
            _ = StoreEditing.Add(store, PdfValue.FromDictionary(child));
            _ = StoreEditing.Add(store, PdfValue.FromInteger(count));
            var catalog = StoreRepairs.FindCatalog(store);
            return recover
                ? catalog?.GetRaw(KnownName.Pages).AsReference() == newest && StoreRepairs.FindCatalog(store) == catalog
                : catalog is null && !store.Trailer.ContainsKey(KnownName.Root);
        });
}
