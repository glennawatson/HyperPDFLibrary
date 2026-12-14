// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks widget descriptions on incomplete fields and button export values in each permitted representation.</summary>
public sealed class PdfFormReadingFuzzTests
{
    /// <summary>Long exports exceed the short-name buffer.</summary>
    private const int LongLength = 129;

    /// <summary>Only widget dictionaries are returned; missing field attributes and actions do not hide subsequent widgets.</summary>
    [Test]
    public void ResolvesAttributesAndWidgetScriptsIndependently() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (needsAppearances, parentType, hasScript) =>
        {
            const string annots = "/Annots [null << /Subtype /Link >> << /Subtype /Widget >> 4 0 R]";
            var request = needsAppearances ? "true" : "false";
            var script = hasScript ? "/V << /JS (validate) >>" : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                $"/AcroForm << /Fields [5 0 R] /NeedAppearances {request} >>",
                annots,
                $"<< /Subtype /Widget /FT /Tx /Parent 5 0 R /AA << {script} >> >>",
                $"<< /T (entry) /Kids [4 0 R] {(parentType ? "/FT /Tx" : string.Empty)} >>");
            var form = PdfDocumentForms.GetForm(doc);
            List<PdfFormWidget> widgets = [];
            List<PdfWidgetScripts> scripts = [];
            PdfFormReading.GetWidgets(form, -1, widgets);
            PdfFormReading.GetScripts(form, -1, scripts);
            PdfFormReading.GetScripts(form, 0, scripts);
            PdfFormReading.GetWidgets(form, 0, widgets);
            return PdfFormReading.NeedAppearances(form) == needsAppearances && widgets is [{ Type: PdfFieldType.Unknown }, { Type: PdfFieldType.Text, Name: "entry" }]
                && (hasScript ? scripts is [{ Validate: "validate" }] : scripts.Count == 0);
        });

    /// <summary>Names and text resolve to the same export value. Empty or missing option entries fall back to Yes.</summary>
    [Test]
    public void ReadsExportNamesAndTextWithoutTruncation() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (extra, useLong) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var store = doc.Objects;
            var form = PdfDocumentForms.GetForm(doc);
            var field = new PdfDictionary(store);
            var widget = new PdfDictionary(store);
            var value = new string('ñ', useLong ? LongLength + extra : 1);
            const string named = "choice";
            var name = store.Names.Intern(named);
            PdfValue[] entries = [PdfValue.FromName(name), PdfValue.FromString(PdfText.Encode(value, store.Version)), PdfValue.FromString([]), PdfValue.Null];
            foreach (var entry in entries)
            {
                field.Set(KnownName.Opt, PdfValue.FromArray(new(store, [entry])));
                var stringValue = entry.AsStringBytes().IsEmpty ? "Yes" : value;
                var expected = entry.Kind == PdfKind.Name ? named : stringValue;
                if (PdfFormReading.GetExportValue(form, field, widget, 0) != expected || store.Names.GetString(PdfFormReading.GetExportName(form, field, widget, 0)) != expected)
                {
                    return false;
                }
            }

            return true;
        });
}
