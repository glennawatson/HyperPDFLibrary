// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks bounded tree walks and the balance of number trees as leaves and internal nodes split.</summary>
public sealed class PdfTreeEditingFuzzTests
{
    /// <summary>The root number in manually assembled trees.</summary>
    private const int Root = 4;

    /// <summary>A tree of this many entries exactly fills a two-level tree.</summary>
    private const int Full = PdfTreeEditing.MaxNodeEntries * PdfTreeEditing.MaxNodeEntries;

    /// <summary>A single number-tree entry has a key and a value.</summary>
    private const int PairSize = 2;

    /// <summary>The number of samples of each sibling.</summary>
    private const int Samples = 500;

    /// <summary>What may be left beside a removed kid.</summary>
    private static readonly string[] Siblings = [string.Empty, "null", "<< /Nums [1 2] /Limits [1 1] >>", "99 0 R", "6 0 R", "7 0 R", "8 0 R", "8 0 R 7 0 R"];

    /// <summary>Insertion splits the full path without changing its root number or losing entries.</summary>
    [Test]
    public void NumberTreeSplitsAndCollapsesWithoutLosingEntries() =>
        Gen.Select(Gen.Bool, Gen.Int[1, PdfTreeEditing.MaxNodeEntries]).Sample(
            static (bulk, extra) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                using var transaction = PdfDocumentEditing.BeginEdit(doc, "Edit numbers");
                var edits = new PdfObjectEdits(transaction, doc.Objects);
                var count = bulk ? Full + extra : Full;
                var entries = Enumerable.Range(0, count).Select(static i => new NameTreeEntry(PdfValue.FromInteger(i), PdfValue.FromInteger(i))).ToList();
                var root = PdfTreeEditing.Build(edits, entries, true, default, budget.Token);
                var end = count + extra;
                for (var i = count; i < end; i++)
                {
                    if (!PdfTreeEditing.TryInsert(edits, root, PdfValue.FromInteger(i), PdfValue.FromInteger(i), true))
                    {
                        return false;
                    }
                }

                edits.Flush();
                var read = new List<NameTreeEntry>();
                NameTree.EnumerateNumbers(edits.Peek(root), read);
                if (!read.Select(static x => x.Value.AsInt32()).SequenceEqual(Enumerable.Range(0, end)))
                {
                    return false;
                }

                for (var i = end - 1; i > 0; i--)
                {
                    if (PdfTreeEditing.TryRemove(edits, root, PdfValue.FromInteger(i), true) != PdfTreeEditing.TreeEditResult.Done)
                    {
                        return false;
                    }
                }

                edits.Flush();
                return edits.Peek(root)!.GetArray(KnownName.Nums) is { Count: PairSize } pair && pair.GetInt32(0) == 0 && pair.GetInt32(1) == 0;
            },
            iter: PdfTreeEditing.MaxNodeEntries);

    /// <summary>Removing the only entry under a kid folds or empties the root, whatever the sibling is.</summary>
    [Test]
    public void RemovalFoldsTheRootAroundAnySibling() =>
        Gen.Int[0, Siblings.Length - 1].Sample(
            static at =>
            {
                using var doc = StructureDocuments.Open(
                    string.Empty,
                    $"<< /Kids [5 0 R {Siblings[at]}] >>",
                    "<< /Nums [0 1] /Limits [0 0 9] >>",
                    WideLeaf(),
                    "<< /Limits [1 2] >>",
                    "<< /Kids [6 0 R] /Limits [1 2] >>");
                using var transaction = PdfDocumentEditing.BeginEdit(doc, "Fold");
                var edits = new PdfObjectEdits(transaction, doc.Objects);
                var removed = PdfTreeEditing.TryRemove(edits, new(Root, 0), PdfValue.FromInteger(0), true);
                return removed == PdfTreeEditing.TreeEditResult.Done && edits.Peek(new(Root, 0)) is not null;
            },
            iter: Samples);

    /// <summary>An edit under a leaf whose limits are written oddly rewrites them.</summary>
    [Test]
    public void ODdLimitsAreRewritten() =>
        Gen.Int[0, PdfTreeEditing.MaxNodeEntries].Sample(static key =>
        {
            using var doc = StructureDocuments.Open(string.Empty, "<< /Kids [5 0 R] >>", "<< /Kids [6 0 R] /Limits [0 0 9] >>", "<< /Nums [0 1] /Limits [0 0 9] >>");
            using var transaction = PdfDocumentEditing.BeginEdit(doc, "Limits");
            var edits = new PdfObjectEdits(transaction, doc.Objects);
            return PdfTreeEditing.TryInsert(edits, new(Root, 0), PdfValue.FromInteger(key), PdfValue.FromInteger(key), true)
                && edits.Peek(new(Root + 1, 0))!.GetArray(KnownName.Limits)!.Count == PairSize;
        });

    /// <summary>A cyclic child is never the root of the replacement, and a large single kids array respects the visit limit.</summary>
    [Test]
    public void CollectedKidsAreBoundedAndExcludeRoot() =>
        Gen.Bool.Sample(static small =>
        {
            using var doc = StructureDocuments.Open(string.Empty, "<< /Kids [4 0 R 5 0 R 5 0 R 6 0 R 7 0 R null] >>", "<< >>", "<< >>", "null");
            var root = StructureDocuments.Dictionary(doc, Root);
            var limit = small ? 1 : int.MaxValue;
            var ids = PdfTreeEditing.CollectKidIds(doc.Objects, root, limit);
            return ids.Count == (small ? 1 : 1 + 1) && ids.TrueForAll(static id => id.Number != Root) && ids.Distinct().Count() == ids.Count;
        });

    /// <summary>Unsupported tree nodes do not leave half an insertion or removal in the transaction.</summary>
    [Test]
    public void UnsupportedBranchesAreNotEdited() =>
        Gen.Select(Gen.OneOf("/Kids []", "/Kids [null]", "/Kids [6 0 R]", "/Kids [5 0 R]", "/Kids [4 0 R] /Limits [0 1]", "/Kids [5 0 R] /Names []", "/Kids [5 0 R] /Nums []", "/Nums 1"), Gen.Byte)
            .Sample(static (entries, number) =>
            {
                using var doc = StructureDocuments.Open(string.Empty, $"<< {entries} >>", "<< /Nums [0 1] >>");
                using var transaction = PdfDocumentEditing.BeginEdit(doc, "Check tree");
                var edits = new PdfObjectEdits(transaction, doc.Objects);
                var id = new PdfObjectId(Root, 0);
                var key = PdfValue.FromInteger(number & 1);
                var removed = PdfTreeEditing.TryRemove(edits, id, key, true);
                return removed == PdfTreeEditing.TreeEditResult.Unsupported && !PdfTreeEditing.TryInsert(edits, id, key, key, true) && edits.Count == 0;
            });

    /// <summary>A key below or above every kid's limits is not in the tree.</summary>
    [Test]
    public void KeysOutsideTheLimitsAreNotFound() =>
        Gen.Int[0, PdfTreeEditing.MaxNodeEntries].Sample(static key =>
        {
            using var doc = StructureDocuments.Open(string.Empty, "<< /Kids [5 0 R] >>", "<< /Nums [2 1 4 1] /Limits [2 4] >>");
            using var transaction = PdfDocumentEditing.BeginEdit(doc, "Outside");
            var edits = new PdfObjectEdits(transaction, doc.Objects);
            var result = PdfTreeEditing.TryRemove(edits, new(Root, 0), PdfValue.FromInteger(key), true);
            var expected = key is PairSize or PairSize + PairSize ? PdfTreeEditing.TreeEditResult.Done : PdfTreeEditing.TreeEditResult.NotFound;
            return result == expected;
        });

    /// <summary>Writes a leaf that holds more entries than a node may.</summary>
    /// <returns>The leaf.</returns>
    private static string WideLeaf()
    {
        var pairs = Enumerable.Range(1, PdfTreeEditing.MaxNodeEntries + 1).Select(static i => string.Create(CultureInfo.InvariantCulture, $"{i} {i}"));
        return $"<< /Nums [{string.Join(' ', pairs)}] /Limits [1 2] >>";
    }
}
