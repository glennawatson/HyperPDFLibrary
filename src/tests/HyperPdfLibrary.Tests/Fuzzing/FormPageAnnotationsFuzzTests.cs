// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that queued widgets keep the annotation array's identity and that unrelated entries survive removal.</summary>
public sealed class FormPageAnnotationsFuzzTests
{
    /// <summary>The existing array's object number.</summary>
    private const int ArrayNumber = 4;

    /// <summary>The widget's object number.</summary>
    private const int WidgetNumber = 5;

    /// <summary>An indirect annotation array stays indirect whether or not the page needs a tab-order entry.</summary>
    [Test]
    public void IndirectArrayKeepsEntriesAndTabOrder() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (setTabs, alreadyTabbed, empty) =>
        {
            using var doc = StructureDocuments.OpenPage(string.Empty, $"/Annots 4 0 R {(alreadyTabbed ? "/Tabs /R" : string.Empty)}", empty ? "[]" : "[<< >>]", "<< /Subtype /Widget >>");
            var widget = PdfValue.FromReference(new(WidgetNumber, 0));
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Change page controls");
            var queued = new FormPageAnnotations(doc);
            var at = queued.Add(0, widget);
            queued.Commit(edit, setTabs);
            var page = PdfDocumentPages.GetPage(doc, 0).Dictionary;
            var original = empty ? 0 : 1;
            if (at != original || page.GetArray(KnownName.Annots)!.GetRaw(at).AsReference() != widget.AsReference()
                || page.GetRaw(KnownName.Annots).AsReference().Number != ArrayNumber)
            {
                return false;
            }

            FormPageAnnotations.Remove(doc, edit, [WidgetNumber + 1], CancellationToken.None);
            FormPageAnnotations.Remove(doc, edit, [WidgetNumber], CancellationToken.None);
            FormPageAnnotations.Remove(doc, edit, [WidgetNumber], CancellationToken.None);
            edit.Commit();
            var saved = PdfDocumentPages.GetPage(doc, 0).Dictionary;
            return saved.GetArray(KnownName.Annots)!.Count == original && saved.ContainsKey(KnownName.Tabs) == (alreadyTabbed || setTabs)
                && (!alreadyTabbed || saved.IsName(KnownName.Tabs, KnownName.R));
        });
}
