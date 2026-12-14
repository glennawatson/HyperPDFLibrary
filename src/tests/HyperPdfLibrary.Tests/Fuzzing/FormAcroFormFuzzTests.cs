// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that adding a default font or rewriting fields preserves other resources and indirect object numbers.</summary>
public sealed class FormAcroFormFuzzTests
{
    /// <summary>Writes form resources both with and without an existing font table and reads back the same indirect fields.</summary>
    [Test]
    public void FormUpdatesPreserveExistingReferences() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (indirectForm, indirectFields, hasFonts, value) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            using var tx = PdfDocumentEditing.BeginEdit(doc, "Set form resources");
            var form = FormAcroForm.Ensure(tx, store).Clone();
            var resources = new PdfDictionary(store);
            var fonts = new PdfDictionary(store);
            if (hasFonts)
            {
                fonts.Set(KnownName.F, PdfValue.FromInteger(value));
                resources.Set(KnownName.Font, PdfValue.FromDictionary(fonts));
            }

            resources.Set(KnownName.Pattern, PdfValue.FromInteger(value));
            form.Set(KnownName.DR, PdfValue.FromDictionary(resources));
            var fields = PdfValue.FromArray(new(store));
            var storedFields = indirectFields ? PdfValue.FromReference(tx.Add(fields)) : fields;
            form.Set(KnownName.Fields, storedFields);
            var storedForm = PdfValue.FromDictionary(form);
            if (indirectForm)
            {
                storedForm = PdfValue.FromReference(tx.Add(storedForm));
            }

            var catalog = store.Catalog.Clone();
            catalog.Set(KnownName.AcroForm, storedForm);
            PdfPageTreeWriter.ReplaceCatalog(tx, store, catalog);
            FormAcroForm.EnsureHelvetica(tx, store);
            FormAcroForm.EnsureHelvetica(tx, store);
            var current = FormAcroForm.Ensure(tx, store).Clone();
            FormAcroForm.SetFields(tx, current, PdfArray.FromNumbers(store, [value]));
            FormAcroForm.Store(tx, store, current);
            current = FormAcroForm.Ensure(tx, store);
            var active = current.GetDictionary(KnownName.DR)!;
            var activeFonts = active.GetDictionary(KnownName.Font)!;
            return store.Catalog.GetRaw(KnownName.AcroForm).AsReference() == storedForm.AsReference()
                && current.GetRaw(KnownName.Fields).AsReference() == storedFields.AsReference()
                && current.GetArray(KnownName.Fields)!.Get(0).AsInt32() == value
                && active.GetInt32(KnownName.Pattern) == value
                && activeFonts.ContainsKey(KnownName.F) == hasFonts
                && activeFonts.GetDictionary(store.Names.Intern(FormFont.FallbackName))!.GetName(KnownName.Subtype) == KnownName.Type1;
        });
}
