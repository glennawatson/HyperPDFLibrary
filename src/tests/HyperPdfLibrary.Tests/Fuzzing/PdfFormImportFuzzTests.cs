// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field import against the values and options that were used to design the field.</summary>
public sealed class PdfFormImportFuzzTests
{
    /// <summary>The number of generated forms.</summary>
    private const int Samples = 48;

    /// <summary>Unknown, direct and missing fields cannot be imported or reset, and no dictionary copy is committed.</summary>
    [Test]
    public void MissingObjectIdsDoNotChangeTheForm() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, direct) =>
        {
            using var doc = FormTestPdf.Open(FormTestPdf.Helvetica, "/FT /Btn /Ff 65536 /T (push)");
            var form = PdfDocumentForms.GetForm(doc);
            var field = FormTestPdf.Annotation(doc);
            var absent = new PdfObjectId(byte.MaxValue + seed, 0);
            using var empty = FormDesignDocuments.OpenPlain(1);
            if (PdfFormImport.ImportValue(PdfDocumentForms.GetForm(empty), 0, 0, ["no field"]))
            {
                return false;
            }

            var handle = new ResolvedWidget(0, 0, field, default, field, direct ? default : absent, PdfFieldType.CheckBox, default);
            var edit = new FormEdit(doc.Objects);
            try
            {
                return !PdfFormImport.ImportValue(form, 0, 0, []) && !PdfFormImport.ImportValue(form, 0, seed + 1, ["x"]) && !PdfFormImport.ImportValue(form, 0, 0, ["x"])
                    && !PdfFormImport.ImportText(form, handle, "x") && !PdfFormImport.ReplaceSelection(form, handle, [0]) && !PdfFormImport.ImportButton(form, handle, "Off")
                    && !PdfFormImport.ImportChoice(form, handle, ["missing"])
                    && !PdfFormActions.ResetField(form, handle) && !PdfFormActions.SetHiddenFlag(ref edit, absent, field, true)
                    && ReferenceEquals(edit.Store, doc.Objects) && !edit.HasChanges;
            }
            finally
            {
                edit.Dispose();
            }
        });

    /// <summary>Choice import recognises labels and export values, drops duplicates and preserves the supported multiplicity.</summary>
    [Test]
    public void ImportedChoicesUseTheFieldsOwnOptions() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Byte,
            Gen.Const(shape.Pick(Enum.GetValues<PdfFieldBorderStyle>())))).Sample(
            static (list, special, suffix, style) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var form = PdfDocumentForms.GetForm(doc);
                const string name = "Choice";
                const string first = "first";
                const string label = "label";
                var second = string.Create(CultureInfo.InvariantCulture, $"second{suffix}");
                var flags = list ? PdfFieldFlags.MultiSelect : PdfFieldFlags.Edit;
                var definition = FormDesignDocuments.Field(list ? PdfFieldType.ListBox : PdfFieldType.ComboBox, name, 0) with
                {
                    Options = [PdfFieldOption.FromValue(first), new(second, label)],
                    Flags = special ? flags : PdfFieldFlags.None,
                    BorderStyle = style,
                    BackgroundColor = special ? PdfFieldColor.Transparent : PdfFieldColor.White,
                    BorderColor = PdfFieldColor.FromRgb(0, (float)suffix / byte.MaxValue, 1),
                    BorderWidth = 1,
                    FontSize = special ? suffix : 0,
                };
                var index = PdfFormFieldCreation.CreateField(doc, definition).Widgets.Single().Index;
                if (!PdfFormImport.ImportValue(form, 0, index, [string.Empty]) || PdfFormImport.ImportValue(form, 0, index, [])
                    || PdfFormImport.ImportValue(form, 0, -1, [first]) || PdfFormEditing.SelectOption(form, 0, index, -1)
                    || PdfFormImport.ImportValue(form, 0, index, ["custom"]) != (!list && special))
                {
                    return false;
                }

                if (!PdfFormEditing.SelectOption(form, 0, index, 0) || !PdfFormImport.ImportValue(form, 0, index, [label, label, first, "absent"]))
                {
                    return false;
                }

                using var reopened = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                var details = PdfFormFieldEditing.GetField(reopened, name)!;
                var expected = list && special ? new[] { first, second } : [second];
                return details.Values.SequenceEqual(expected) && details.Options.SequenceEqual(definition.Options)
                    && details.BorderStyle == style && FormDesignDocuments.FindDanglingReferences(reopened).Count == 0;
            },
            iter: Samples);

    /// <summary>Button import selects a control by export value without changing another field.</summary>
    [Test]
    public void ImportedButtonsIdentifyTheSelectedControl() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (value, radio) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var form = PdfDocumentForms.GetForm(doc);
                var export = string.Create(CultureInfo.InvariantCulture, $"yes{value}");
                PdfWidgetPlacement[] controls = [FormDesignDocuments.Place(0, 0) with { ExportValue = "other" }, FormDesignDocuments.Place(0, 1) with { ExportValue = export }];
                var definition = radio
                    ? new PdfFieldDefinition(PdfFieldType.RadioButton, "switch", controls)
                    : FormDesignDocuments.Field(PdfFieldType.CheckBox, "switch", 0) with { ExportValue = export };
                var field = PdfFormFieldCreation.CreateField(doc, definition);
                var index = field.Widgets[^1].Index;
                if (PdfFormImport.ImportValue(form, 0, index, ["absent"]) || !PdfFormImport.ImportValue(form, 0, index, [export])
                    || !PdfFormImport.ImportValue(form, 0, index, [export]) || !PdfFormEditing.SetChecked(form, 0, index, true))
                {
                    return false;
                }

                var before = FormDesignDocuments.Widgets(doc, 0);
                var details = PdfFormFieldEditing.GetField(doc, definition.Name)!;
                return before.Count(static w => w.IsChecked) == 1 && before[^1].IsChecked && details.Value == export
                    && (radio || (details.IsChecked && PdfFormImport.ImportValue(form, 0, index, ["Off"]) && !FormDesignDocuments.Widgets(doc, 0).Single().IsChecked));
            },
            iter: Samples);
}
