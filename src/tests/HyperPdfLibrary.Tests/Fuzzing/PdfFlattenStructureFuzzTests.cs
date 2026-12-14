// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the connection between flattened drawings, marked content ids and the structure parent tree.</summary>
public sealed class PdfFlattenStructureFuzzTests
{
    /// <summary>The owner of both annotations.</summary>
    private const int Owner = 5;

    /// <summary>The first annotation object.</summary>
    private const int First = 6;

    /// <summary>The first id not used in the original drawing.</summary>
    private const int FirstMcid = 3;

    /// <summary>Two draws on one page get fresh ids, even when the old owners array omitted a mark already in the content.</summary>
    [Test]
    public void NewMarksStartAfterExistingContentAndOwners() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (existing, indirect, drawn) =>
        {
            const string owners = "[5 0 R]";
            const string kids = "[null 9 0 R << /Type /OBJR /Obj 7 0 R >>]";
            var treeEntry = existing ? $"0 {(indirect ? "8 0 R" : owners)}" : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                "/StructTreeRoot 4 0 R",
                "/StructParents 0 /Annots [6 0 R 7 0 R] /Contents 10 0 R",
                $"<< /Type /StructTreeRoot /K 5 0 R /ParentTree << /Nums [{treeEntry} 1 5 0 R 2 5 0 R] >> >>",
                $"<< /Type /StructElem /S /Form /P 4 0 R /Pg 3 0 R /K {(indirect ? "11 0 R" : kids)} >>",
                "<< /Type /Annot /Subtype /Square /StructParent 1 >>",
                "<< /Type /Annot /Subtype /Square /StructParent 2 >>",
                owners,
                "<< /Type /OBJR /Obj 6 0 R >>",
                MiniPdf.Stream(string.Empty, "/Span << /MCID 2 >> BDC 0 0 m EMC"),
                kids);
            var page = PdfDocumentPages.GetPage(doc, 0);
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Mark drawings");
            var structure = PdfFlattenStructure.Create(doc, edit)!;
            var first = structure.Release(0, page, StructureDocuments.Dictionary(doc, First), new(First, 0), true);
            var second = structure.Release(0, page, StructureDocuments.Dictionary(doc, First + 1), new(First + 1, 0), drawn);
            var key = structure.GetNewPageKey(0);
            structure.Finish();
            edit.Commit();
            var tree = doc.Catalog.GetDictionary(KnownName.StructTreeRoot)!.GetDictionary(KnownName.ParentTree);
            var result = NameTree.FindNumber(tree, existing ? 0 : key).AsArray()!;
            var refs = StructureDocuments.Dictionary(doc, Owner).GetArray(KnownName.K)!;
            return first.Mcid == FirstMcid && second.Mcid == (drawn ? FirstMcid + 1 : -1) && structure.TaggedContent == (drawn ? 1 + 1 : 1)
                && structure.Artifacts == 0 && structure.Dropped.Any(static id => id.Number == First + FirstMcid)
                && (key == -1) == existing && result.GetRaw(FirstMcid).AsReference().Number == Owner && result.GetRaw(1).IsNull
                && result.GetRaw(0).IsReference == existing && refs.GetDictionary(1)!.GetRaw(KnownName.Pg).AsReference() == page.Id
                && refs.Count == (drawn ? FirstMcid : FirstMcid - 1);
        });

    /// <summary>A missing owner, a direct annotation or a nonmatching structure child never claims a drawing's content.</summary>
    [Test]
    public void MissingStructureReferencesProduceOnlyArtifacts() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (missing, list, drawn) =>
        {
            using var doc = StructureDocuments.Open(
                "/StructTreeRoot 4 0 R",
                $"<< /ParentTree << /Nums [1 {(missing ? "99 0 R" : "5 0 R")}] >> >>",
                $"<< /Type /StructElem /K {(list ? "[1 << /S /Span /Obj 6 0 R >>]" : "<< /Obj 7 0 R >>")} >>");
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Check unowned drawings");
            var page = PdfDocumentPages.GetPage(doc, 0);
            var structure = PdfFlattenStructure.Create(doc, edit)!;
            var annotation = new PdfDictionary(doc.Objects);
            var direct = structure.Release(0, page, annotation, default, drawn);
            annotation.Set(KnownName.StructParent, PdfValue.FromInteger(1));
            var unmatched = structure.Release(0, page, annotation, new(First, 0), drawn);
            return direct == unmatched && direct.Kind == (drawn ? PdfFlattenMarkingKind.Artifact : PdfFlattenMarkingKind.None) && structure.GetNewPageKey(0) == -1;
        });
}
