// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the shape, inheritance and object identity of rewritten page trees.</summary>
public sealed class PdfPageTreeWriterFuzzTests
{
    /// <summary>The ordinary one-page fixture's page tree root.</summary>
    private const int RootNumber = 2;

    /// <summary>The indirect intermediate node that can supply the new leaf node.</summary>
    private const int OldNode = 4;

    /// <summary>Bounded samples for trees with several thousand pages.</summary>
    private const int LargeSamples = 2;

    /// <summary>More old nodes than the walk keeps room for between rewrites.</summary>
    private const int WideNodes = 4100;

    /// <summary>Old nodes that fit the kept list but not the kept set of visited numbers.</summary>
    private const int NearRetainedNodes = 4060;

    /// <summary>Direct pages become indirect when written, even under a direct root or an absent tree.</summary>
    [Test]
    public void DirectLeavesAcquireIdsAndPointToTheWrittenRoot() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (directCatalog, missingRoot, wrongGeneration) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Repair page references");
            var store = doc.Objects;
            var catalog = store.Catalog.Clone();
            if (missingRoot)
            {
                _ = catalog.Remove(KnownName.Pages);
            }
            else
            {
                catalog.Set(KnownName.Pages, PdfValue.FromDictionary(catalog.GetDictionary(KnownName.Pages)!));
            }

            if (directCatalog)
            {
                edit.SetTrailerEntry(KnownName.Root, PdfValue.FromDictionary(catalog));
            }

            PdfPageTreeWriter.ReplaceCatalog(edit, store, catalog);
            var page = new PdfDictionary(store);
            page.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
            page.Set(KnownName.Parent, PdfValue.FromReference(new(RootNumber, wrongGeneration ? 1 : 0)));
            var slots = new PdfPageSlot[] { new(PdfValue.FromDictionary(page), -1) };
            var written = PdfPageTreeWriter.Write(edit, store, slots)!;
            var root = store.Catalog.GetDictionary(KnownName.Pages)!;
            var kids = root.GetArray(KnownName.Kids)!;
            return written.Length == 1 && kids.GetRaw(0).IsReference && kids.GetRaw(0).AsReference() == written[0].Id
                && kids.GetDictionary(0)!.GetRaw(KnownName.Parent).AsReference() == store.Catalog.GetRaw(KnownName.Pages).AsReference();
        });

    /// <summary>A balanced rewrite reuses a previous parent only when none of its children inherit page attributes.</summary>
    [Test]
    public void BalancedTreePushesAttributesBeforeDeletingOldNodes() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (inherits, missing) =>
        {
            var old = $"<< /Type /Pages /Parent 2 0 R /Kids [3 0 R] /Count 1 {(inherits ? "/Rotate 90" : string.Empty)} >>";
            using var doc = StructureDocuments.Open(string.Empty, old);
            var store = doc.Objects;
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Balance pages");
            var root = store.Catalog.GetDictionary(KnownName.Pages)!.Clone();
            var oldRef = PdfValue.FromReference(new(OldNode, 0));
            var direct = new PdfDictionary(store);
            direct.Set(KnownName.Kids, PdfValue.FromArray(new(store)));
            root.Set(KnownName.Kids, PdfValue.FromArray(new(store, [oldRef, oldRef, PdfValue.FromDictionary(direct), default])));
            edit.Replace(new(RootNumber, 0), PdfValue.FromDictionary(root));
            var page = new PdfDictionary(store);
            page.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
            page.Set(KnownName.Parent, oldRef);
            var slots = new PdfPageSlot[PdfPageTreeWriter.FanOut + 1];
            for (var i = 0; i < slots.Length; i++)
            {
                slots[i] = new(PdfValue.FromReference(edit.Add(PdfValue.FromDictionary(page))), -1);
            }

            if (missing)
            {
                slots[0] = new(default, -1);
            }

            var written = PdfPageTreeWriter.Write(edit, store, slots);
            var children = store.Catalog.GetDictionary(KnownName.Pages)!.GetArray(KnownName.Kids)!;
            var first = children.GetDictionary(0)!;
            var leaf = first.GetArray(KnownName.Kids)!.GetDictionary(1)!;
            return (written is null) == missing && first.GetInt32(KnownName.Count) == PdfPageTreeWriter.FanOut && children.GetDictionary(1)!.GetInt32(KnownName.Count) == 1
                && children.GetRaw(0).AsReference().Equals(oldRef.AsReference()) != inherits && leaf.ContainsKey(KnownName.Rotate) == inherits
                && leaf.GetRaw(KnownName.Parent).AsReference() == children.GetRaw(0).AsReference();
        });

    /// <summary>Each child holds the smallest power of the fan-out that lets one node of children cover the pages.</summary>
    [Test]
    public void ChildCapacityIsTheSmallestCoveringPower() =>
        Gen.Int[PdfPageTreeWriter.FanOut + 1, int.MaxValue].Sample(static count =>
        {
            var capacity = (long)PdfPageTreeWriter.ChildCapacity(count);
            var power = (long)PdfPageTreeWriter.FanOut;
            while (power < capacity)
            {
                power *= PdfPageTreeWriter.FanOut;
            }

            return power == capacity && capacity * PdfPageTreeWriter.FanOut >= count
                && (capacity == PdfPageTreeWriter.FanOut || capacity < count);
        });

    /// <summary>The walk of the old tree stops at the depth limit, so nodes below it are left in place.</summary>
    [Test]
    public void OldNodesBelowTheDepthLimitAreKept() =>
        Gen.Int[1, 8].Sample(static extra =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Flatten a deep tree");
            var chain = new PdfObjectId[PdfLimits.MaxPageTreeDepth + extra];
            var below = new PdfArray(store);
            for (var i = chain.Length - 1; i >= 0; i--)
            {
                var node = new PdfDictionary(store);
                node.Set(KnownName.Kids, PdfValue.FromArray(below));
                chain[i] = edit.Add(PdfValue.FromDictionary(node));
                below = new(store, [PdfValue.FromReference(chain[i])]);
            }

            var root = store.Catalog.GetDictionary(KnownName.Pages)!.Clone();
            root.Set(KnownName.Kids, PdfValue.FromArray(below));
            edit.Replace(new(RootNumber, 0), PdfValue.FromDictionary(root));
            var page = new PdfDictionary(store);
            page.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
            _ = PdfPageTreeWriter.Write(edit, store, [new(PdfValue.FromDictionary(page), -1)]);
            edit.Commit();
            return Array.TrueForAll(chain[..PdfLimits.MaxPageTreeDepth], id => StoreReading.GetObject(store, id).IsNull)
                && Array.TrueForAll(chain[PdfLimits.MaxPageTreeDepth..], id => !StoreReading.GetObject(store, id).IsNull);
        });

    /// <summary>A walk over thousands of old nodes deletes them all, whether they are indirect or written in place.</summary>
    [Test]
    public void VeryWideOldTreesAreFlattened() =>
        Gen.Int[0, 8].Sample(
            static extra =>
            {
                // The collections grow past their retained size at different counts, so each case leaves a different one too large.
                ReadOnlySpan<int> counts = [WideNodes, NearRetainedNodes, -WideNodes];
                foreach (var count in counts)
                {
                    using var doc = StructureDocuments.Open(string.Empty);
                    var store = doc.Objects;
                    using var edit = PdfDocumentEditing.BeginEdit(doc, "Flatten a wide tree");
                    var total = Math.Abs(count) + extra;
                    var kids = new PdfArray(store, total);
                    for (var i = 0; i < total; i++)
                    {
                        var node = new PdfDictionary(store);
                        node.Set(KnownName.Kids, PdfValue.FromArray(new(store)));
                        kids.Add(count > 0 ? PdfValue.FromReference(edit.Add(PdfValue.FromDictionary(node))) : PdfValue.FromDictionary(node));
                    }

                    var root = store.Catalog.GetDictionary(KnownName.Pages)!.Clone();
                    root.Set(KnownName.Kids, PdfValue.FromArray(kids));
                    edit.Replace(new(RootNumber, 0), PdfValue.FromDictionary(root));
                    var page = new PdfDictionary(store);
                    page.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
                    var written = PdfPageTreeWriter.Write(edit, store, [new(PdfValue.FromDictionary(page), -1)]);
                    edit.Commit();
                    var rootKids = store.Catalog.GetDictionary(KnownName.Pages)!.GetArray(KnownName.Kids)!;
                    if (written!.Length != 1 || rootKids.Count != 1 || (count > 0 && !StoreReading.GetObject(store, kids.GetRaw(total - 1).AsReference()).IsNull))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: LargeSamples);

    /// <summary>A third tree level is used precisely when two levels no longer have enough room.</summary>
    [Test]
    public void ChildCapacityBoundsEveryLevel() =>
        Gen.Bool.Sample(
            static overflow =>
            {
                const int square = PdfPageTreeWriter.FanOut * PdfPageTreeWriter.FanOut;
                var count = overflow ? square + 1 : square;
                using var doc = StructureDocuments.Open(string.Empty);
                using var edit = PdfDocumentEditing.BeginEdit(doc, "Write deep tree");
                var slots = new PdfPageSlot[count];
                var page = new PdfDictionary(doc.Objects);
                page.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
                Array.Fill(slots, new(PdfValue.FromDictionary(page), -1));
                var entries = PdfPageTreeWriter.Write(edit, doc.Objects, slots)!;
                return entries.Length == count && entries.Select(static entry => entry.Id).Distinct().Count() == count
                    && doc.Catalog.GetDictionary(KnownName.Pages)!.GetArray(KnownName.Kids)!.GetDictionary(0)!.GetInt32(KnownName.Count) == PdfPageTreeWriter.ChildCapacity(count);
            },
            iter: LargeSamples);
}
