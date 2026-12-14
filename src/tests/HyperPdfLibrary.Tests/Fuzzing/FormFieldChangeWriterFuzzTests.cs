// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the written entries of fields when appearance, action and button state definitions change.</summary>
public sealed class FormFieldChangeWriterFuzzTests
{
    /// <summary>The field object in the generated page.</summary>
    private const int Field = 4;

    /// <summary>Changing export values keeps a default only when the corresponding PDF state remains valid.</summary>
    [Test]
    public void ButtonsRetainOnlyValidDefaultStates() =>
        Gen.Select(Gen.OneOf("Off", "Yes", "Previous"), Gen.Byte).Sample(static (original, index) =>
        {
            using var doc = StructureDocuments.OpenPage(
                "/AcroForm << /Fields [4 0 R] >>",
                "/Annots [4 0 R]",
                $"<< /Type /Annot /Subtype /Widget /FT /Btn /T (box) /Rect [0 0 10 10] /V /Off /DV /{original} /AP << /N << /Off << >> /Yes << >> >> >> >>");
            var result = PdfFormFieldEditing.ChangeField(doc, "box", new() { ExportValues = ["Yes"], IsChecked = true, BorderColor = PdfFieldColor.FromRgb((float)index / byte.MaxValue, 0, 1) });
            var field = StructureDocuments.Dictionary(doc, Field);
            return result.Applied && field.GetName(KnownName.V) == doc.Objects.Names.Intern("Yes") && (original == "Previous"
                ? !field.ContainsKey(KnownName.DV)
                : field.GetName(KnownName.DV) == doc.Objects.Names.Intern(original));
        });

    /// <summary>A rich value keeps the markup in sync, and clearing a push button's actions removes its activation.</summary>
    [Test]
    public void WrittenMarkupTracksEditsAndActivationCanBeCleared() =>
        Gen.Byte.Sample(static index =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var text = $"entry {index}";
            var definition = FormDesignDocuments.Text("rich", index) with { Flags = PdfFieldFlags.RichTextOrRadiosInUnison };
            var button = FormDesignDocuments.Field(PdfFieldType.PushButton, "button", 0) with { Actions = new() { Activate = "previous" } };
            _ = PdfFormFieldCreation.CreateFields(doc, [definition, button]);
            var value = PdfFormFieldEditing.ChangeField(doc, definition.Name, new() { Value = text });
            var cleared = PdfFormFieldEditing.ChangeField(doc, button.Name, new() { Actions = new() });
            var details = PdfFormFieldEditing.GetField(doc, definition.Name)!;
            var form = doc.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.Fields)!;
            var first = form.GetDictionary(0)!;
            return value.Applied && cleared.Applied && details.Value == text && first.GetText(doc.Objects.Names.Intern("RV"u8))!.Contains(text, StringComparison.Ordinal)
                && PdfFormFieldEditing.GetField(doc, button.Name)!.Actions is null;
        });
}
