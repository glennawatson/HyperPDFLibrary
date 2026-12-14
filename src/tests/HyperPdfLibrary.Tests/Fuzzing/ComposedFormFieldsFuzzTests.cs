// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks widget grouping, exported radio choices and absolute page indexes in form definitions.</summary>
public sealed class ComposedFormFieldsFuzzTests
{
    /// <summary>Radio widgets share a parent while an independent check box retains its own export value.</summary>
    [Test]
    public void RepeatedNamesGroupInPlacementOrder() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (firstPage, selected, named) =>
        {
            const int SecondPage = 2;
            var radio = new PdfFormField(PdfFieldType.RadioButton, "group") { Tooltip = "Select", Options = [new("v", "label")], MaxLength = firstPage, FontSize = 1 };
            var other = new PdfFormField(PdfFieldType.CheckBox, "box") { ExportValue = "On", Value = "Yes", IsChecked = true };
            var checkedRadio = radio with { IsChecked = selected, ExportValue = named ? "second" : null };
            var report = new PdfComposeReport(SecondPage, []) { FirstPageIndex = firstPage, FormWidgets = [new(radio, 1, default), new(other, 1, default), new(checkedRadio, SecondPage, default)] };
            var definitions = ComposedFormFields.CreateDefinitions(report);
            var group = definitions[0];
            return definitions.Count == SecondPage && group.Name == radio.Name && group.Widgets.Length == SecondPage
                && group.Value == (selected ? checkedRadio.ExportValue ?? "Choice2" : null) && group.ExportValue is null
                && group.Widgets[0].PageIndex == firstPage && group.Widgets[1].PageIndex == firstPage + 1 && group.Widgets[1].ExportValue == checkedRadio.ExportValue
                && group.MaxLength == firstPage && group.Options.SequenceEqual(radio.Options) && group.Tooltip == radio.Tooltip
                && definitions[1].Name == other.Name && definitions[1].ExportValue == other.ExportValue && definitions[1].Value == other.Value && definitions[1].IsChecked;
        });
}
