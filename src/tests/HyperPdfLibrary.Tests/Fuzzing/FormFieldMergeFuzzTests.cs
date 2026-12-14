// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks choice edits and button exports through the field writer and reader.</summary>
public sealed class FormFieldMergeFuzzTests
{
    /// <summary>A field without a usable rectangle can still have its border style or width changed independently.</summary>
    [Test]
    public void BorderEditsRetainTheUnchangedMember() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (width, extra) =>
        {
            using var doc = StructureDocuments.OpenPage(
                "/AcroForm << /Fields [4 0 R] >>",
                "/Annots [4 0 R]",
                "<< /T (entry) /FT /Tx /Subtype /Widget /BS << /W 1 /S /S >> >>");
            const string name = "entry";
            var change = width ? new PdfFieldChanges { BorderWidth = extra + 1 } : new PdfFieldChanges { BorderStyle = PdfFieldBorderStyle.Dashed };
            var result = PdfFormFieldEditing.ChangeField(doc, name, change);
            var details = PdfFormFieldEditing.GetField(doc, name)!;
            return result.Applied && details.BorderWidth - (width ? extra + 1 : 1) is 0
                && details.BorderStyle == (width ? PdfFieldBorderStyle.Solid : PdfFieldBorderStyle.Dashed);
        });

    /// <summary>Names that resemble a parameter suffix remain in the reason returned to the caller.</summary>
    [Test]
    public void ReasonsPreserveNamesAndOmitOnlyTheRuntimeSuffix() =>
        Gen.Bool.Sample(static parameter =>
        {
            const string message = "The value 'a (Parameter example)' is not an option.";
            var exception = new ArgumentException(message, parameter ? nameof(parameter) : null);
            return FormFieldMerge.ReadReason(exception.Message, exception.ParamName) == message
                && FormFieldMerge.ReadReason(message, nameof(parameter)) == message;
        });

    /// <summary>Each kind of choice field selects, clears and filters options, preserving free text only in an editable combo box.</summary>
    /// <returns>The generated edits.</returns>
    [Test]
    public Task SelectionsFollowOptionAndValueChanges() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(static async (suffix, combo, editable) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var label = suffix.ToString(CultureInfo.InvariantCulture);
            var flags = editable ? PdfFieldFlags.Edit : PdfFieldFlags.None;
            if (!combo)
            {
                flags = PdfFieldFlags.MultiSelect;
            }

            var field = FormDesignDocuments.Field(combo ? PdfFieldType.ComboBox : PdfFieldType.ListBox, "choice", 0) with
            {
                Flags = flags,
                Options = [new("a", label), new("b", "B")],
                Values = combo ? ["a"] : ["a", "b"],
            };
            _ = PdfFormFieldCreation.CreateField(doc, field);
            var change = new PdfFieldChanges { Options = [new("b", "B"), new("c", label)] };
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, change).Applied).IsTrue();
            string[] expected = combo && !editable ? [] : [combo ? "a" : "b"];
            await Assert.That(PdfFormFieldEditing.GetField(doc, field.Name)!.Values.SequenceEqual(expected)).IsTrue();
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, new() { Value = "c" }).Applied).IsTrue();
            await Assert.That(PdfFormFieldEditing.GetField(doc, field.Name)!.Value).IsEqualTo("c");
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, new() { Value = string.Empty }).Applied).IsTrue();
            await Assert.That(PdfFormFieldEditing.GetField(doc, field.Name)!.Values.Length).IsEqualTo(0);
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, new() { Values = ["b"], ExportValues = [label] }).Applied).IsFalse();
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, new() { Values = ["b"], Tooltip = string.Empty }).Applied).IsTrue();
            await Assert.That(PdfFormFieldEditing.GetField(doc, field.Name)!.Value).IsEqualTo("b");
        });

    /// <summary>Button state edits keep the selected export, reject the wrong number of new names and retain the new bounds.</summary>
    /// <returns>The generated edits.</returns>
    [Test]
    public Task ButtonEditsKeepValuesAndAppearancesTogether() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(static async (suffix, radio, checkedState) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var field = FormDesignDocuments.Field(radio ? PdfFieldType.RadioButton : PdfFieldType.CheckBox, "button", 0);
            _ = PdfFormFieldCreation.CreateField(doc, field);
            var export = string.Create(CultureInfo.InvariantCulture, $"With space {suffix}");
            var changes = radio ? new PdfFieldChanges { ExportValues = [export], Value = export } : new PdfFieldChanges { ExportValues = [export], IsChecked = checkedState };
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, changes).Applied).IsTrue();
            var box = FormDesignDocuments.Box(1);
            await Assert.That(PdfFormFieldEditing.SetWidgetBounds(doc, field.Name, 0, box).Applied).IsTrue();
            var details = PdfFormFieldEditing.GetField(doc, field.Name)!;
            await Assert.That(details.Widgets[0].Bounds).IsEqualTo(box);
            await Assert.That(details.Widgets[0].ExportValue).IsEqualTo(export);
            await Assert.That(details.IsChecked).IsEqualTo(radio || checkedState);
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, new() { ExportValues = [] }).Applied).IsFalse();
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, new() { AddFlags = PdfFieldFlags.Combo }).Applied).IsFalse();
            await Assert.That(PdfFormFieldEditing.ChangeField(doc, field.Name, new() { AddFlags = PdfFieldFlags.Multiline }).Applied).IsFalse();
        });
}
