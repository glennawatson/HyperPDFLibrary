// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks allocation of parent-tree keys and storage of a widget under a structure root.</summary>
public sealed class FormStructureWriterFuzzTests
{
    /// <summary>The former child of the root.</summary>
    private const int Child = 5;

    /// <summary>An empty operation has no edits. A real widget receives a nonnegative key regardless of a negative hint.</summary>
    [Test]
    public void TaggedWidgetsUseANewNonnegativeKey() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (existing, documentChild, seed) =>
        {
            var element = documentChild ? "/S /Document" : string.Empty;
            var tree = existing ? " /ParentTree 6 0 R" : string.Empty;
            using var doc = StructureDocuments.Open(
                "/StructTreeRoot 4 0 R",
                $"<< /Type /StructTreeRoot /K 5 0 R /ParentTreeNextKey -1 {tree} >>",
                $"<< /Type /StructElem {element} /P 4 0 R >>",
                $"<< /Nums [{seed} 5 0 R] >>");
            using var edit = StoreTransactions.BeginTransaction(doc.Objects, "Tag widget");
            var writer = FormStructureWriter.Create(doc, edit)!;
            writer.Commit();
            FormStructureRemoval.Create(doc, edit)!.Commit();
            if (StoreEditing.HasEdits(doc.Objects))
            {
                return false;
            }

            var widget = edit.Add(PdfValue.FromDictionary(new(doc.Objects)));
            var page = PdfDocumentPages.GetPage(doc, 0).Id;
            var key = writer.Add(widget, documentChild ? page : default);
            writer.Commit();
            var root = doc.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            var parent = documentChild ? StructureDocuments.Dictionary(doc, Child) : root;
            var tagged = NameTree.FindNumber(root.GetDictionary(KnownName.ParentTree), key).AsDictionary()!;
            var kids = parent.GetArray(KnownName.K)!;
            return key == (existing ? seed + 1 : 0) && root.GetInt32(KnownName.ParentTreeNextKey) == key + 1
                && ReferenceEquals(kids.GetDictionary(kids.Count - 1), tagged) && tagged.IsName(KnownName.S, KnownName.Form)
                && tagged.GetDictionary(KnownName.K)!.GetRaw(KnownName.Obj).AsReference() == widget;
        });

    /// <summary>A parent-tree number outside the supported integer range cannot wrap to a negative key.</summary>
    [Test]
    public void ExhaustedParentKeysDoNotWrap() =>
        Gen.Bool.Sample(static nextKey =>
        {
            using var doc = StructureDocuments.Open(
                "/StructTreeRoot 4 0 R",
                nextKey ? "<< /ParentTreeNextKey 2147483647 >>" : "<< /ParentTree << /Nums [2147483647 5 0 R] >> >>",
                "<< >>");
            using var edit = StoreTransactions.BeginTransaction(doc.Objects, "Tag widget");
            _ = Assert.Throws<OverflowException>(() => FormStructureWriter.Create(doc, edit)!.Add(new(Child, 0), default));
            return !StoreEditing.HasEdits(doc.Objects);
        });
}
