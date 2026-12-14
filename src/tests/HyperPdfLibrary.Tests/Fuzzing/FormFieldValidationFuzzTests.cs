// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks name collisions and the font and appearance restrictions for archival forms.</summary>
public sealed class FormFieldValidationFuzzTests
{
    /// <summary>Archival text needs an embedded font, but a button with no caption and a signature do not.</summary>
    [Test]
    public void ArchivalRulesFollowWhatTheFieldDraws() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf("FontFile", "FontFile2", "FontFile3")).Sample(static (embedded, caption, fileKey) =>
        {
            var descriptor = embedded ? $"/FontDescriptor << /{fileKey} 4 0 R >>" : string.Empty;
            var program = MiniPdf.Stream(string.Empty, Encoding.Latin1.GetString(TestFont.Create()));
            using var doc = StructureDocuments.Open($"/AcroForm << /DR << /Font << /F1 << /Subtype /TrueType {descriptor} >> >> >> >>", program);
            foreach (var type in Enum.GetValues<PdfFieldType>())
            {
                var definition = FormDesignDocuments.Field(type, "x", 0) with { DefaultAppearance = "/F1 12 Tf", Caption = caption ? "Label" : null };
                FormFieldValidation.CheckConformance(doc, definition, 0);
                _ = Assert.Throws<InvalidOperationException>(() => FormFieldValidation.CheckConformance(doc, definition with { GenerateAppearances = false }, 1));
                _ = Assert.Throws<InvalidOperationException>(() => FormFieldValidation.CheckConformance(doc, definition with { Actions = new() { Activate = "go()" } }, 1));
                var needsFont = type is PdfFieldType.Text or PdfFieldType.ComboBox or PdfFieldType.ListBox || (type == PdfFieldType.PushButton && caption);
                if (needsFont && !embedded)
                {
                    _ = Assert.Throws<InvalidOperationException>(() => FormFieldValidation.CheckConformance(doc, definition, 1));
                }
                else
                {
                    FormFieldValidation.CheckConformance(doc, definition, 1);
                }
            }
        });

    /// <summary>Nesting below a field, reusing a terminal name and replacing a group with a terminal are all rejected.</summary>
    [Test]
    public void TerminalAndGroupNamesCannotCollide() =>
        Gen.Byte.Sample(static row =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var field = FormDesignDocuments.Text("group.leaf", row);
            _ = PdfFormFieldCreation.CreateField(doc, field);
            var child = $"{field.Name}.child";
            foreach (var name in new[] { "group", field.Name, child })
            {
                _ = Assert.Throws<InvalidOperationException>(() => PdfFormFieldCreation.CreateField(doc, field with { Name = name }));
            }

            return PdfFormFieldEditing.GetField(doc, field.Name) is not null && PdfFormFieldEditing.GetField(doc, child) is null;
        });
}
