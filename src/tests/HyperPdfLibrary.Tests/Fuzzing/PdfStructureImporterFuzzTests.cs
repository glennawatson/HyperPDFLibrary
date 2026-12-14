// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the parent-tree entries, paths and annotation references copied between tagged documents.</summary>
public sealed class PdfStructureImporterFuzzTests
{
    /// <summary>The top-level root entry used by the source and destination catalogs.</summary>
    private const string Catalog = "/StructTreeRoot 4 0 R /MarkInfo << /Marked true >>";

    /// <summary>The reference of the source structure root.</summary>
    private const string RootReference = "4 0 R";

    /// <summary>The reference of the second structure element of a source.</summary>
    private const string SecondElement = "6 0 R";

    /// <summary>A structure root with nothing in it.</summary>
    private const string EmptyTree = "<< /Type /StructTreeRoot >>";

    /// <summary>A referenced owner missing from the root's kids remains reachable, even if its source ancestors form a loop.</summary>
    [Test]
    public void MissingRootEdgesAreRepairedWhenCopyingOwners() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (cycle, namedRoot) =>
        {
            using var source = StructureDocuments.OpenPage(
                Catalog,
                "/StructParents 0",
                $"<< /K {(namedRoot ? "5 0 R" : "[null]")} /ParentTree << /Nums [0 [5 0 R]] >> >>",
                $"<< /S /P /Pg 3 0 R /P {(cycle ? "6 0 R" : RootReference)} /K [0 6 0 R << /Type /MCR /Pg 99 0 R >>] >>",
                "<< /S /Span /P 5 0 R /K 5 0 R >>");
            using var target = StructureDocuments.Open(Catalog, "<< /Type /StructTreeRoot >>");
            PdfDocumentPageOperations.InsertPages(target, 0, source, [0]);
            var page = PdfDocumentPages.GetPage(target, 0);
            var root = target.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            var top = root.GetArray(KnownName.K)!;
            var parent = top.GetDictionary(0)!;
            var owners = NameTree.FindNumber(root.GetDictionary(KnownName.ParentTree), page.Dictionary.GetInt32(KnownName.StructParents, -1)).AsArray()!;
            if (top.GetRaw(0).AsReference() != owners.GetRaw(0).AsReference() || parent.GetRaw(KnownName.P).AsReference() != target.Catalog.GetRaw(KnownName.StructTreeRoot).AsReference())
            {
                return false;
            }

            var kids = parent.GetArray(KnownName.K)!;
            var nested = kids.GetDictionary(1);
            return kids.GetRaw(0).AsInteger(-1) == 0 && (cycle
                ? nested is not null && nested.GetRaw(KnownName.P).AsReference() == top.GetRaw(0).AsReference() && !nested.ContainsKey(KnownName.K)
                : kids.Count == 1);
        });

    /// <summary>Direct and indirect kids arrays produce the same structure; both annotation and page owners name the copied content.</summary>
    [Test]
    public void CopiesRemapPageAndAnnotationOwners() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (indirect, twoTops, existingMap) =>
        {
            const string descendants = "[0 << /Type /MCR /Pg 3 0 R /MCID 0 >> << /Type /OBJR /Obj 7 0 R >>]";
            var tops = twoTops ? "[5 0 R 6 0 R]" : "[5 0 R]";
            using var source = StructureDocuments.OpenPage(
                Catalog,
                "/StructParents 0 /Annots [7 0 R]",
                $"<< /Type /StructTreeRoot /K {(indirect ? "8 0 R" : tops)} /ParentTree << /Nums [0 [6 0 R 5 0 R null] 1 6 0 R] >> /RoleMap << /Custom /Span >> /ClassMap << /Unused << >> >> >>",
                $"<< /Type /StructElem /S /Sect /P 4 0 R /Pg 3 0 R /K {(twoTops ? "1" : "6 0 R")} >>",
                $"<< /Type /StructElem /S /Custom /P {(twoTops ? RootReference : "5 0 R")} /Pg 3 0 R /ID (old) /Ref [5 0 R] /K {(indirect ? "9 0 R" : descendants)} >>",
                "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] /StructParent 1 >>",
                tops,
                descendants);
            using var target = StructureDocuments.Open(
                Catalog,
                $"<< /Type /StructTreeRoot /K 5 0 R /ParentTreeNextKey 1 {(existingMap ? "/RoleMap << /Custom /P >>" : string.Empty)} >>",
                "[]");
            using var budget = FuzzInputs.Budget();
            PdfDocumentPageOperations.InsertPages(target, 0, source, [0], null, budget.Token);
            var root = target.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            var page = PdfDocumentPages.GetPage(target, 0);
            var annots = page.Dictionary.GetArray(KnownName.Annots)!;
            var tree = root.GetDictionary(KnownName.ParentTree)!;
            var owners = NameTree.FindNumber(tree, page.Dictionary.GetInt32(KnownName.StructParents, -1)).AsArray()!;
            var owner = owners.GetDictionary(0)!;
            var kids = owner.GetArray(KnownName.K)!;
            var annotationKey = annots.GetDictionary(0)!.GetInt32(KnownName.StructParent, -1);
            return root.GetRaw(KnownName.K).IsReference && root.GetArray(KnownName.K)!.Count == 1 && root.GetArray(KnownName.K)!.GetDictionary(0) is not null
                && owner.GetRaw(KnownName.Pg).AsReference() == page.Id && !owner.ContainsKey(KnownName.ID) && !owner.ContainsKey(KnownName.Ref)
                && kids.GetDictionary(1)!.GetRaw(KnownName.Pg).AsReference() == page.Id && kids.GetDictionary(kids.Count - 1)!.GetRaw(KnownName.Obj).AsReference() == annots.GetRaw(0).AsReference()
                && NameTree.FindNumberRaw(tree, annotationKey).AsReference() == owners.GetRaw(0).AsReference()
                && root.GetDictionary(KnownName.RoleMap)!.NameText("Custom") == (existingMap ? "P" : "Span");
        });

    /// <summary>Only an indirect annotation with a parent-tree key has its owner copied, and an element with no page keeps none.</summary>
    [Test]
    public void AnnotationsWithoutKeysAndElementsWithoutPagesAreLeftAlone() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (keyed, direct, paged) =>
        {
            var key = keyed ? "/StructParent 1" : string.Empty;
            var subject = $"<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] {key} >>";
            var annotation = direct ? subject : "7 0 R";
            var pageEntry = paged ? "/Pg 3 0 R" : string.Empty;
            using var source = StructureDocuments.OpenPage(
                Catalog,
                $"/Annots [3 {annotation}]",
                $"<< /Type /StructTreeRoot /K 5 0 R /ParentTree << /Nums [1 {SecondElement}] >> >>",
                $"<< /Type /StructElem /S /Sect /P {RootReference} /K {SecondElement} >>",
                $"<< /Type /StructElem /S /Link /P 5 0 R {pageEntry} /K 0 >>",
                subject);
            using var target = StructureDocuments.Open(Catalog, EmptyTree);
            PdfDocumentPageOperations.InsertPages(target, 0, source, [0]);
            var root = target.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            if (!keyed || direct)
            {
                return !root.ContainsKey(KnownName.K);
            }

            var section = root.GetArray(KnownName.K)!.GetDictionary(0)!;
            var link = section.GetArray(KnownName.K)!.GetDictionary(0)!;
            return link.ContainsKey(KnownName.Pg) == paged && link.ContainsKey(KnownName.K) == paged;
        });

    /// <summary>A looping chain of parents without a page ends the search and still copies the element.</summary>
    [Test]
    public void ParentLoopsWithoutAPageEnd() =>
        Gen.Bool.Sample(static owns =>
        {
            using var source = StructureDocuments.OpenPage(
                Catalog,
                "/Annots [5 0 R]",
                $"<< /Type /StructTreeRoot /ParentTree << /Nums [1 {(owns ? SecondElement : "7 0 R")}] >> >>",
                "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /StructParent 1 >>",
                $"<< /Type /StructElem /S /Link /P {SecondElement} /K 0 >>",
                "<< /Type /StructElem /S /Link /P 7 0 R /K 0 >>");
            using var target = StructureDocuments.Open(Catalog, EmptyTree);
            PdfDocumentPageOperations.InsertPages(target, 0, source, [0]);
            var root = target.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            var top = root.GetArray(KnownName.K)!.GetDictionary(0)!;
            return !top.ContainsKey(KnownName.Pg);
        });

    /// <summary>An absent annotation owner does not abort the copy or create a parent-tree entry that points nowhere.</summary>
    [Test]
    public void DanglingOwnersAreNotCopied() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (pageOwners, rootInstead) =>
        {
            using var source = StructureDocuments.OpenPage(
                Catalog,
                $"/Annots [5 0 R] {(pageOwners ? "/StructParents 0" : string.Empty)}",
                $"<< /Type /StructTreeRoot /ParentTree << /Nums [0 [null 99 0 R] 1 {(rootInstead ? RootReference : "99 0 R")}] >> >>",
                "<< /Type /Annot /Subtype /Text /StructParent 1 >>");
            using var target = StructureDocuments.Open(Catalog, "<< /Type /StructTreeRoot >>");
            PdfDocumentPageOperations.InsertPages(target, 0, source, [0]);
            var page = PdfDocumentPages.GetPage(target, 0);
            var root = target.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            return !page.Dictionary.GetArray(KnownName.Annots)!.GetDictionary(0)!.ContainsKey(KnownName.StructParent)
                && !root.ContainsKey(KnownName.K) && root.ContainsKey(KnownName.ParentTree) == pageOwners;
        });
}
