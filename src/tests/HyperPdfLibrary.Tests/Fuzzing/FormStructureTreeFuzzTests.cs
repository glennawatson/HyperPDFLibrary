// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that parent-tree entries survive adjacent insertions and removals without resolving their references.</summary>
public sealed class FormStructureTreeFuzzTests
{
    /// <summary>The numbered value the leaf points to.</summary>
    private const int Target = 4;

    /// <summary>Removing references preserves marked-content numbers on both sides of each removed kid.</summary>
    [Test]
    public void RemovingKidsRetainsTheirNeighbors() =>
        Gen.Byte.Sample(static number =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var kept = PdfValue.FromInteger(number);
            var gone = PdfValue.FromReference(new(Target, 0));
            var children = new PdfArray(doc.Objects, [kept, gone, kept, gone]);
            var result = FormStructureTree.RemoveKids(doc.Objects, PdfValue.FromArray(children), [Target]);
            return result is not null && result.Items.SequenceEqual([kept, kept]);
        });

    /// <summary>Missing and overly deep nodes are left unchanged, while removing the only pair drops its leaf limits.</summary>
    [Test]
    public void BoundariesLeaveNoStaleLimits() =>
        Gen.Byte.Sample(static key =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            using var edit = StoreTransactions.BeginTransaction(store, "Remove final parent key");
            var leaf = new PdfDictionary(store);
            var reference = PdfValue.FromReference(new(Target, 0));
            leaf.Set(KnownName.Nums, PdfValue.FromArray(new(store, [PdfValue.FromInteger(key), reference])));
            leaf.Set(KnownName.Limits, PdfValue.FromArray(PdfArray.FromNumbers(store, [key, key])));
            var value = PdfValue.FromDictionary(leaf);
            var limited = FormStructureTree.RemoveEntries(edit, store, value, [key], PdfLimits.MaxNesting);
            var absent = FormStructureTree.RemoveEntries(edit, store, reference, [key], 0);
            var changed = FormStructureTree.RemoveEntries(edit, store, value, [key], 0).AsDictionary()!;
            var removed = FormStructureTree.RemoveKids(store, reference, [Target]);
            var kept = FormStructureTree.RemoveKids(store, reference, []);
            var owner = FormStructureTree.FindContainer(store, leaf, new(Target, 0));
            return limited.Equals(value) && absent.Equals(reference) && !changed.ContainsKey(KnownName.Limits) && changed.GetArray(KnownName.Nums)!.Count == 0
                && removed?.Count == 0 && kept is null && ReferenceEquals(owner.Dictionary, leaf);
        });

    /// <summary>A changed leaf keeps all surviving key-value pairs and advertises their true limits.</summary>
    [Test]
    public void RemovingOnePairPreservesAllOtherReferences() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (indirect, first, seed) =>
        {
            var lower = seed;
            var upper = seed + 1;
            using var doc = StructureDocuments.Open(string.Empty, "<< /Type /StructElem >>");
            var store = doc.Objects;
            using var edit = StoreTransactions.BeginTransaction(store, "Change the parent tree");
            var reference = PdfValue.FromReference(new(Target, 0));
            var leaf = new PdfDictionary(store);
            leaf.Set(KnownName.Nums, PdfValue.FromArray(new(store, [PdfValue.FromInteger(lower), reference, PdfValue.FromInteger(upper), reference])));
            leaf.Set(KnownName.Limits, PdfValue.FromArray(PdfArray.FromNumbers(store, [lower, upper])));
            var value = PdfValue.FromDictionary(leaf);
            var root = new PdfDictionary(store);
            root.Set(KnownName.Kids, PdfValue.FromArray(new(store, [indirect ? PdfValue.FromReference(edit.Add(value)) : value])));
            var removed = first ? lower : upper;
            var kept = first ? upper : lower;
            var result = FormStructureTree.RemoveEntries(edit, store, PdfValue.FromDictionary(root), [removed], 0).AsDictionary()!;
            var child = result.GetArray(KnownName.Kids)!.GetDictionary(0)!;
            var limits = child.GetArray(KnownName.Limits)!;
            var before = NameTree.FindNumberRaw(result, kept);
            var extended = FormStructureTree.AppendEntries(edit, store, PdfValue.FromDictionary(result), [new(upper + 1, reference)]).AsDictionary()!;
            return !before.IsNull && before.Equals(reference) && NameTree.FindNumberRaw(result, removed).IsNull
                && limits.GetInt32(0) == kept && limits.GetInt32(1) == kept && NameTree.FindNumberRaw(extended, upper + 1).Equals(reference);
        });

    /// <summary>When the kids array itself is indirect, it keeps its object number. A single child is not an array object.</summary>
    [Test]
    public void AppendingKidsPreservesTheExistingChild() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (array, indirect, seed) =>
        {
            using var doc = StructureDocuments.Open(string.Empty, "<< /S /Document >>");
            var store = doc.Objects;
            using var edit = StoreTransactions.BeginTransaction(store, "Append structure children");
            var original = PdfValue.FromReference(new(Target, 0));
            var root = new PdfDictionary(store);
            var existing = array ? PdfValue.FromArray(new(store, [original])) : original;
            var stored = array && indirect ? PdfValue.FromReference(edit.Add(existing)) : existing;
            root.Set(KnownName.K, stored);
            var rootId = doc.Objects.Trailer.GetRaw(KnownName.Root).AsReference();
            var parent = FormStructureTree.FindContainer(store, root, rootId);
            var extra = PdfValue.FromInteger(seed);
            FormStructureTree.AppendKids(edit, store, root, [extra]);
            var kids = root.GetArray(KnownName.K)!;
            return parent.Id.Number == Target && kids.GetRaw(0).Equals(original) && kids.GetInt32(1) == seed
                && (root.GetRaw(KnownName.K).IsReference == (array && indirect));
        });
}
