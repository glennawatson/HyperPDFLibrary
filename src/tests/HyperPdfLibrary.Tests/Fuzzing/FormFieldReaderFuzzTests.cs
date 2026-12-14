// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks legacy field type strings, colour arrays and choice defaults against the public field details.</summary>
public sealed class FormFieldReaderFuzzTests
{
    /// <summary>The field dictionary after the catalog, page tree and page.</summary>
    private const int Field = 4;

    /// <summary>Reads the first default string in an array and accepts legacy widget border arrays.</summary>
    [Test]
    public void ChoiceDefaultsAndWidgetColorsAreDecoded() =>
        Gen.Select(Gen.Bool, Gen.Byte, Gen.Bool).Sample(static (empty, width, cmyk) =>
        {
            var value = empty ? "[]" : "[(second) (first)]";
            var color = cmyk ? "[0 1 1 0]" : "[1]";
            var border = string.Create(CultureInfo.InvariantCulture, $"[0 0 {width}]");
            var widget = $"<< /Subtype /Widget /Border {border} /MK << /BC {color} /BG [0 0] >> >>";
            using var doc = StructureDocuments.Open(
                "/AcroForm << /Fields [4 0 R] >>",
                $"<< /FT (Ch) /T (list) /Kids [{widget} null] /DV {value} /Opt [(first) (second)] >>");
            var details = PdfFormFieldEditing.GetField(doc, "list")!;
            var dictionary = StructureDocuments.Dictionary(doc, Field);
            var expected = empty ? string.Empty : "second";
            return details.Type == PdfFieldType.ListBox && details.DefaultValue == (empty ? null : expected)
                && details.Widgets.Single().Location.PageIndex == -1 && details.BorderWidth - width is 0
                && details.BorderColor == (cmyk ? PdfFieldColor.FromRgb(1, 0, 0) : PdfFieldColor.White)
                && details.BackgroundColor == PdfFieldColor.Transparent && FormValues.ReadText(dictionary, details.Type) == expected;
        });

    /// <summary>Missing form defaults and non-widget children do not invent geometry or text values.</summary>
    [Test]
    public void TerminalWithoutControlsUsesFieldDefaults() =>
        Gen.Bool.Sample(static nonempty =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var dictionary = new PdfDictionary(doc.Objects);
            dictionary.Set(KnownName.FT, PdfValue.FromName(KnownName.Tx));
            var kids = new PdfArray(doc.Objects);
            kids.Add(PdfValue.FromDictionary(new(doc.Objects)));
            dictionary.Set(KnownName.Kids, PdfValue.FromArray(kids));
            var values = new PdfArray(doc.Objects);
            if (nonempty)
            {
                values.Add(PdfValue.FromString("before"u8.ToArray()));
            }

            dictionary.Set(KnownName.V, PdfValue.FromArray(values));
            var node = new FormFieldNode("x", default, dictionary, null);
            node.Widgets.Add(new(dictionary, default));
            var details = FormFieldReader.Read(doc, node, [])!;
            return details.Quadding == 0 && details.DefaultAppearance.Length == 0 && details.Widgets.Length == 0 && details.Value == (nonempty ? "before" : null);
        });
}
