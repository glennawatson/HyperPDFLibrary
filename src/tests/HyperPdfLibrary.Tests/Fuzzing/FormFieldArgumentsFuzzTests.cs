// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that illegal definitions fail before any part of the field is written.</summary>
public sealed class FormFieldArgumentsFuzzTests
{
    /// <summary>The number of generated definitions.</summary>
    private const int Samples = 12;

    /// <summary>Broken names, placements, numbers, flags and options must leave a new document without a form.</summary>
    [Test]
    public void RefusesInvalidDefinitionsBeforeCreatingFields() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (row, alternate) =>
            {
                var text = FormDesignDocuments.Text("field", row);
                var choice = text with { Type = PdfFieldType.ListBox, Options = [new("one", "label")] };
                var radio = text with { Type = PdfFieldType.RadioButton };
                var widget = text.Widgets.Single();
                using var doc = FormDesignDocuments.OpenPlain(1);
                FormFieldArguments.Check(doc, choice with { Type = PdfFieldType.ComboBox, Flags = PdfFieldFlags.Edit, Value = "free" });
                FormFieldArguments.Check(doc, choice with { Value = "one" });
                var bad = alternate ? float.NaN : float.NegativeInfinity;
                PdfFieldDefinition[] definitions =
                [
                    text with { Name = alternate ? ".field" : "field.." },
                    text with { Name = string.Empty },
                    text with { Name = new('a', FormFieldNames.MaxLength + row + 1) },
                    text with { Name = "field\nname" },
                    text with { Type = PdfFieldType.Unknown },
                    text with { Type = (PdfFieldType)(-1) },
                    text with { Widgets = [] },
                    text with { Widgets = [widget with { PageIndex = alternate ? -1 : 1 }] },
                    text with { Widgets = [widget with { Bounds = default }] },
                    text with { Widgets = [widget with { Bounds = new(0, 0, float.PositiveInfinity, 1) }] },
                    text with { Widgets = [widget with { ExportValue = "one" }] },
                    text with { Flags = PdfFieldFlags.Pushbutton },
                    text with { Flags = PdfFieldFlags.Comb },
                    text with { Flags = PdfFieldFlags.Comb | PdfFieldFlags.Multiline, MaxLength = 1 },
                    text with { Flags = PdfFieldFlags.Password, Value = "written" },
                    text with { Flags = PdfFieldFlags.Password, DefaultValue = "stored" },
                    text with { Flags = PdfFieldFlags.Password | PdfFieldFlags.RichTextOrRadiosInUnison },
                    text with { MaxLength = -1 },
                    text with { FontSize = bad },
                    text with { Quadding = alternate ? -1 : int.MaxValue },
                    text with { MaxLength = 1, Value = "long" },
                    text with { Options = choice.Options },
                    text with { Type = PdfFieldType.Signature, Value = "bad" },
                    text with { Type = PdfFieldType.PushButton, DefaultValue = "bad" },
                    text with { ExportValue = "bad" },
                    text with { Type = PdfFieldType.CheckBox, ExportValue = string.Empty },
                    text with { LockedFields = ["other"] },
                    choice with { MaxLength = 1 },
                    choice with { Options = [] },
                    choice with { Options = [default] },
                    choice with { Options = [choice.Options[0], choice.Options[0]] },
                    choice with { Values = ["one", "one"] },
                    choice with { Value = "missing" },
                    radio with { Value = "missing" },
                    radio with { Widgets = [widget with { ExportValue = alternate ? "Off" : string.Empty }] },
                    radio with { Widgets = [widget with { ExportValue = "same" }, widget with { ExportValue = "same" }] },
                    text with { BorderWidth = alternate ? -1 : bad },
                    text with { BorderStyle = (PdfFieldBorderStyle)(-1) },
                    text with { BorderColor = PdfFieldColor.FromRgb(-1, 0, 0) },
                    text with { BorderColor = PdfFieldColor.FromRgb(0, float.PositiveInfinity, 1) },
                    text with { BackgroundColor = PdfFieldColor.FromRgb(0, 1, float.NaN) },
                ];
                return RejectsAll(definitions);
            },
            iter: Samples);

    /// <summary>Checks that a refused field did not leave a form in the document.</summary>
    /// <param name="definitions">The invalid field definitions.</param>
    /// <returns>Whether all were rejected without a partial write.</returns>
    private static bool RejectsAll(PdfFieldDefinition[] definitions)
    {
        using var doc = FormDesignDocuments.OpenPlain(1);
        foreach (var definition in definitions)
        {
            try
            {
                _ = PdfFormFieldCreation.CreateField(doc, definition);
                return false;
            }
            catch (ArgumentException)
            {
                if (PdfFormReading.HasForm(PdfDocumentForms.GetForm(doc)))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
