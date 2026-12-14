// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the field hierarchy when a group loses its last old child while another child is added.</summary>
public sealed class FormFieldTreeFuzzTests
{
    /// <summary>The group field in the fixture.</summary>
    private const int Group = 4;

    /// <summary>New children and terminal widget parents prevent removal of the parent.</summary>
    [Test]
    public void RetainedParentsKeepTheReplacementChild() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (widgetParent, add) =>
        {
            const string groupName = "parent";
            using var doc = StructureDocuments.Open(
                "/AcroForm << /Fields [4 0 R] >>",
                $"<< /T (parent) /Kids [5 0 R {(widgetParent ? "<< /Subtype /Widget >>" : string.Empty)}] >>",
                "<< /T (old) /FT /Tx /Subtype /Widget >>");
            var store = doc.Objects;
            var index = FormFieldIndex.Build(doc, CancellationToken.None);
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Replace child");
            var tree = new FormFieldTree(edit, store, index);
            var parent = index.Find(groupName)!;
            var old = index.Find("parent.old")!;
            var replacement = edit.Add(PdfValue.FromDictionary(new(store)));
            if (add)
            {
                tree.AddKid(parent.Id, replacement);
            }

            tree.Detach(old);
            tree.ResolveOrphans();
            tree.Write();
            var retained = widgetParent || add;
            if (tree.Orphans.Contains(Group) == retained)
            {
                return false;
            }

            var kids = StoreReading.GetDictionary(store, parent.Id)!.GetArray(KnownName.Kids)!;
            var surviving = widgetParent ? 1 : 0;
            return !retained || (kids.Count == surviving + (add ? 1 : 0) && (!add || kids.GetRaw(surviving).AsReference() == replacement));
        });

    /// <summary>Direct groups cannot be extended, and previously missing Fields and Kids arrays receive only the new references.</summary>
    [Test]
    public void MissingArraysStartEmpty() =>
        Gen.Bool.Sample(static root =>
        {
            using var doc = StructureDocuments.Open("/AcroForm << /Fields [4 0 R << /T (direct) >>] >>", "<< /T (parent) >>");
            var store = doc.Objects;
            var index = FormFieldIndex.Build(doc, CancellationToken.None);
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Add child");
            var tree = new FormFieldTree(edit, store, index);
            _ = Assert.Throws<InvalidOperationException>(() => tree.EnsureGroup("direct"));
            var parent = root ? default : tree.EnsureGroup("parent");
            var child = edit.Add(PdfValue.FromDictionary(new(store)));
            tree.AddKid(parent, child);
            tree.Write();
            var form = new PdfDictionary(store);
            tree.WriteFields(form);
            var entries = root ? form.GetArray(KnownName.Fields) : StoreReading.GetDictionary(store, parent)!.GetArray(KnownName.Kids);
            return entries?.Count == 1 && entries.GetRaw(0).AsReference() == child;
        });
}
