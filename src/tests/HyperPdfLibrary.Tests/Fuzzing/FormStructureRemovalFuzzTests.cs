// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that untagging a widget never overwrites the object named by a single-child reference.</summary>
public sealed class FormStructureRemovalFuzzTests
{
    /// <summary>The form structure element.</summary>
    private const int Holder = 6;

    /// <summary>The parent tree reference to the form element.</summary>
    private const string HolderRef = "6 0 R";

    /// <summary>The optional indirect kids array.</summary>
    private const int Kids = 8;

    /// <summary>The number of entries in a parent-tree key and value pair.</summary>
    private const int PairLength = 2;

    /// <summary>The page's single widget reference.</summary>
    private const string Annotations = "/Annots [4 0 R]";

    /// <summary>An empty batch leaves the tree alone; a mistaken mapping does not remove an unrelated structure element.</summary>
    [Test]
    public void UnrelatedStructureKidsSurviveRemoval() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (empty, unrelated) =>
        {
            var kid = unrelated ? "1" : "<< /Type /OBJR /Obj 4 0 R >>";
            using var doc = StructureDocuments.OpenPage(
                "/StructTreeRoot 5 0 R",
                Annotations,
                "<< /Subtype /Widget /StructParent 0 >>",
                "<< /Type /StructTreeRoot /K 1 /ParentTree << /Nums [0 6 0 R] >> >>",
                $"<< /Type /StructElem /S /Form /P 5 0 R /K {kid} >>");
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Remove references to a widget");
            var removal = FormStructureRemoval.Create(doc, edit)!;
            if (!empty)
            {
                var widget = PdfDocumentPages.GetPage(doc, 0).Dictionary.GetArray(KnownName.Annots)!;
                removal.Add(widget.GetRaw(0).AsReference(), widget.GetDictionary(0)!);
            }

            removal.Commit();
            edit.Commit();
            var root = doc.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            return root.GetInt32(KnownName.K, 0) == 1
                && root.GetDictionary(KnownName.ParentTree)!.GetArray(KnownName.Nums)!.Count == (empty ? PairLength : 0)
                && (StoreReading.GetDictionary(doc.Objects, new(Holder, 0)) is not null) == (empty || unrelated);
        });

    /// <summary>A damaged parent pointer or number-tree value must not create a dangling structure child.</summary>
    [Test]
    public void RemovingWithMissingParentsKeepsTheReachableElement() =>
        Gen.Select(Gen.OneOf(string.Empty, "/P 99 0 R"), Gen.OneOf(HolderRef, "99 0 R", "null"), Gen.Bool).Sample(static (parent, entry, hasKey) =>
        {
            var key = hasKey ? "/StructParent 0" : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                "/AcroForm << /Fields [4 0 R] >> /StructTreeRoot 5 0 R",
                Annotations,
                $"<< /Subtype /Widget /T (n) /FT /Tx /Rect [0 0 10 10] {key} >>",
                $"<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 {entry}] >> >>",
                $"<< /Type /StructElem /S /Form {parent} /K << /Type /OBJR /Obj 4 0 R >> >>");
            if (PdfFormFieldRemoval.RemoveField(doc, "n").Removed.Length != 1)
            {
                return false;
            }

            var holder = doc.Catalog.GetDictionary(KnownName.StructTreeRoot)!.GetDictionary(KnownName.K);
            return holder is not null && (!hasKey || entry != HolderRef || !holder.ContainsKey(KnownName.K));
        });

    /// <summary>A tree root with one child can hold its reference, an array of references or a reference to the array.</summary>
    [Test]
    public void RemovingTheOnlyTaggedWidgetDoesNotLeaveDanglingKids() =>
        Gen.Select(Gen.OneOf(HolderRef, "[6 0 R]", "8 0 R"), Gen.Bool, Gen.Bool).Sample(static (kids, form, viaArray) =>
        {
            const string reference = "<< /Type /OBJR /Obj 4 0 R >>";
            var objectReference = viaArray ? $"[{reference}]" : reference;
            using var doc = StructureDocuments.OpenPage(
                "/AcroForm << /Fields [4 0 R] >> /StructTreeRoot 5 0 R",
                Annotations,
                "<< /Subtype /Widget /T (n) /FT /Tx /Rect [0 0 10 10] /StructParent 0 >>",
                $"<< /Type /StructTreeRoot /K {kids} /ParentTree 7 0 R >>",
                $"<< /Type /StructElem /S /{(form ? "Form" : "Span")} /P 5 0 R /K {objectReference} >>",
                "<< /Nums [0 6 0 R] >>",
                "[6 0 R]");
            using var budget = FuzzInputs.Budget();
            var result = PdfFormFieldRemoval.RemoveField(doc, "n", budget.Token);
            var root = doc.Catalog.GetDictionary(KnownName.StructTreeRoot)!;
            if (result.Removed.Length != 1 || root.GetDictionary(KnownName.ParentTree)!.GetArray(KnownName.Nums)!.Count != 0)
            {
                return false;
            }

            if (!form)
            {
                return !StructureDocuments.Dictionary(doc, Holder).ContainsKey(KnownName.K);
            }

            var raw = root.GetRaw(KnownName.K);
            return kids == "8 0 R" ? raw.AsReference().Number == Kids && root.GetArray(KnownName.K) is { Count: 0 } : raw.IsNull;
        });
}
