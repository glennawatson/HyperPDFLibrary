// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks edits to mixed parent-tree entries, including indirect arrays and repeated child nodes.</summary>
public sealed class PdfParentTreeFuzzTests
{
    /// <summary>The first added key, just beyond the original four entries.</summary>
    private const int FirstAdded = 4;

    /// <summary>The object number removed from the page's owners.</summary>
    private const int RemovedElement = 8;

    /// <summary>More entries than one parent-tree leaf holds.</summary>
    private const int LargeTree = 65;

    /// <summary>The slot naming the surviving element.</summary>
    private const int RetainedSlot = 2;

    /// <summary>Rewriting the tree preserves its root, remaining owners and key order even if an old child names its parent.</summary>
    [Test]
    public void RewrittenEntriesKeepSurvivingOwners() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (rootRef, treeRef, arrayRef, large) =>
        {
            const string slots = "[8 0 R null 9 0 R 1]";
            var leaf = $"<< /Nums [0 {(arrayRef ? "7 0 R" : slots)} 1 8 0 R 2 9 0 R /invalid null 3 123] >>";
            var tree = $"<< /Kids [6 0 R null << /Kids [{(treeRef ? "5 0 R" : "6 0 R")}] >>] >>";
            var root = $"<< /Type /StructTreeRoot /ParentTree {(treeRef ? "5 0 R" : tree)} >>";
            using var doc = StructureDocuments.Open($"/StructTreeRoot {(rootRef ? "4 0 R" : root)}", root, tree, leaf, slots, "<< >>", "<< >>");
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Rewrite parent tree");
            var parents = PdfParentTree.Load(edit, doc.Objects)!;
            parents.ClearMarkedContent(-1, [0]);
            parents.RemoveElements([RemovedElement]);
            parents.ClearMarkedContent(0, [RemovedElement]);
            parents.ClearMarkedContent(0, [FirstAdded - 1]);
            parents.Remove(FirstAdded - 1);
            if (!parents.Get(1).IsNull || parents.Get(0).IsReference != arrayRef)
            {
                return false;
            }

            var added = large ? LargeTree : 1;
            for (var i = 0; i < added; i++)
            {
                var key = parents.TakeKey();
                if (key != FirstAdded + i)
                {
                    return false;
                }

                parents.Set(key, PdfValue.FromInteger(i));
            }

            parents.Write();
            edit.Commit();
            var written = doc.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            var numbers = written.GetDictionary(KnownName.ParentTree)!;
            var owners = NameTree.FindNumber(numbers, 0).AsArray()!;
            return written.GetRaw(KnownName.ParentTree).IsReference == treeRef && numbers.ContainsKey(KnownName.Kids) == large
                && written.GetInt32(KnownName.ParentTreeNextKey) == FirstAdded + added && NameTree.FindNumberRaw(numbers, FirstAdded + added - 1).AsInteger(-1) == added - 1
                && NameTree.FindNumberRaw(numbers, 0).IsReference == arrayRef && owners.GetRaw(0).IsNull && owners.GetRaw(1).IsNull
                && owners.GetRaw(FirstAdded - 1).IsNull && owners.GetRaw(RetainedSlot).AsReference().Number == RemovedElement + 1;
        });

    /// <summary>Exhausted key space cannot wrap into a negative key; an untagged document has no parent tree.</summary>
    [Test]
    public void ExhaustedKeysCannotWrap() =>
        Gen.Bool.Sample(static tagged =>
        {
            using var doc = StructureDocuments.Open(tagged ? "/StructTreeRoot << /ParentTreeNextKey 2147483647 >>" : string.Empty);
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Read parent keys");
            var tree = PdfParentTree.Load(edit, doc.Objects);
            if (tree is null)
            {
                return !tagged;
            }

            _ = Assert.Throws<OverflowException>(() => tree.TakeKey());
            return tagged;
        });
}
