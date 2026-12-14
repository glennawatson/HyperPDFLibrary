// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that successive field creations append calculation entries and retain button defaults.</summary>
public sealed class FormFieldCreationFuzzTests
{
    /// <summary>Creating a calculated button appends it to the existing order and stores its default as a button state.</summary>
    [Test]
    public void CalculatedButtonsKeepTheirOrderAndDefault() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (fallback, checkedState, draw) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            const string export = "Select";
            var field = FormDesignDocuments.Field(PdfFieldType.CheckBox, "first", 0) with
            {
                Actions = new() { Calculate = "event.value = 1" },
                ExportValue = export,
                IsChecked = checkedState,
                DefaultValue = fallback ? export : null,
                GenerateAppearances = draw,
            };
            var first = PdfFormFieldCreation.CreateField(doc, field);
            var second = PdfFormFieldCreation.CreateField(doc, field with { Name = "second" });
            var form = doc.Catalog.GetDictionary(KnownName.AcroForm)!;
            var order = form.GetArray(KnownName.CO)!;
            var dictionary = FormDesignDocuments.Dictionary(doc, first.FieldId);
            return order.GetRaw(0).AsReference() == first.FieldId && order.GetRaw(1).AsReference() == second.FieldId
                && dictionary.ContainsKey(KnownName.DV) == fallback
                && (!fallback || dictionary.GetName(KnownName.DV) == doc.Objects.Names.Intern(export));
        });
}
