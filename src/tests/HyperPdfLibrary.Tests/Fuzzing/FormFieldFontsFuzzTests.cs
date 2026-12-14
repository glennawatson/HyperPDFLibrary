// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font selection against an absent, incomplete or populated form resource dictionary.</summary>
public sealed class FormFieldFontsFuzzTests
{
    /// <summary>Default fonts belong to the form and cannot be taken from unrelated dictionaries.</summary>
    [Test]
    public void OnlyNamedFormResourcesSupplyAFont() =>
        Gen.Select(
            Gen.OneOf(string.Empty, "/AcroForm << >>", "/AcroForm << /DR << >> >>", "/AcroForm << /DR << /Font << /Helv 4 0 R >> >> >>"),
            Gen.OneOf("0 g", "/Helv 12 Tf", "/Other 12 Tf"),
            Gen.Bool).Sample(static (catalog, appearance, implicitFont) =>
        {
            using var doc = StructureDocuments.Open(catalog, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            var da = implicitFont ? null : appearance;
            var expected = catalog.Contains("/Helv", StringComparison.Ordinal) && (implicitFont || appearance.StartsWith("/Helv", StringComparison.Ordinal));
            var font = FormFieldFonts.FindInForm(doc, da);
            return (font?.GetName(KnownName.BaseFont) == doc.Objects.Names.Intern("Helvetica")) == expected
                && !FormFieldFonts.IsEmbeddedInForm(doc, da);
        });
}
