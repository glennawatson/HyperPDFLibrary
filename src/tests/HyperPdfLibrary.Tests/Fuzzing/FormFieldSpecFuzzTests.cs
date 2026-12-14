// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how field definitions become field and widget dictionaries.</summary>
public sealed class FormFieldSpecFuzzTests
{
    /// <summary>Sorting uses the displayed labels but never changes the caller's options or the selected export values.</summary>
    [Test]
    public void SortingChoicesPreservesTheUsersSelection() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (sort, multi, row) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            PdfFieldOption[] options = [new("x", "Zulu"), new("a", string.Empty), new("y", "Bee")];
            var definition = FormDesignDocuments.Field(PdfFieldType.ListBox, "group.list", row) with
            {
                Options = options,
                Values = multi ? ["x", "a"] : ["x"],
                DefaultValue = "a",
                Flags = (sort ? PdfFieldFlags.Sort : default) | (multi ? PdfFieldFlags.MultiSelect : default),
            };
            var spec = FormFieldSpec.Create(definition);
            var field = new PdfDictionary(doc.Objects);
            FormFieldBuilder.WriteField(doc.Objects, field, spec);
            var indices = field.GetArray(KnownName.I)!;
            var saved = spec.Options.Select(static entry => entry.Value);
            var selected = Enumerable.Range(0, indices.Count).Select(i => spec.Options[indices.GetInt32(i)].Value);
            return options[0].Value == "x" && saved.SequenceEqual(sort ? ["a", "y", "x"] : ["x", "a", "y"])
                && selected.Order(StringComparer.Ordinal).SequenceEqual(definition.Values.Order(StringComparer.Ordinal))
                && field.GetText(KnownName.DV) == definition.DefaultValue && spec.Partial == "list";
        });

    /// <summary>Buttons store their activation action and rich text fields store the rich value, style, and length limit.</summary>
    [Test]
    public void RichValuesAndActivationsSurviveWriting() =>
        Gen.Select(Gen.Bool, Gen.Byte, Gen.Bool).Sample(static (explicitSize, row, empty) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var value = empty ? string.Empty : "a < b";
            var definition = FormDesignDocuments.Text("text", row) with
            {
                DefaultAppearance = explicitSize ? "/Café 10 Tf" : "/Café 0 Tf",
                Value = value,
                Flags = PdfFieldFlags.RichTextOrRadiosInUnison,
                MaxLength = byte.MaxValue,
            };
            var field = new PdfDictionary(doc.Objects);
            FormFieldBuilder.WriteField(doc.Objects, field, FormFieldSpec.Create(definition));
            var widget = new PdfDictionary(doc.Objects);
            var action = explicitSize ? new PdfFieldActions { Activate = value } : new PdfFieldActions { ActivateUri = "https://example.org/" };
            FormFieldActionData.WriteWidget(doc.Objects, widget, definition with { Type = PdfFieldType.PushButton, Actions = action });
            var stored = widget.GetDictionary(KnownName.A)!;
            return stored.IsName(KnownName.S, explicitSize ? KnownName.JavaScript : KnownName.URI)
                && field.GetStringBytes(KnownName.DA).SequenceEqual(Encoding.Latin1.GetBytes(definition.DefaultAppearance))
                && field.GetInt32(KnownName.MaxLen) == byte.MaxValue && !string.IsNullOrEmpty(field.GetText(KnownName.DS))
                && field.ContainsKey(doc.Objects.Names.Intern("RV"u8)) != empty;
        });
}
