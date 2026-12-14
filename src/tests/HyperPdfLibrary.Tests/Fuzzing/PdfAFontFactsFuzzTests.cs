// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which simple fonts are treated as standard fonts without an embedded replacement.</summary>
public sealed class PdfAFontFactsFuzzTests
{
    /// <summary>Each recognized compact program replaces a generated standard face, regardless of its program bytes.</summary>
    [Test]
    public void CompactProgramSubtypesAreExaminedIndependently() =>
        Gen.Select(Gen.OneOf("Times-Roman", "Helvetica"), Gen.Byte).Sample(static (name, data) =>
        {
            const string unsupported = "NotCompact";
            foreach (var subtype in new[] { "Type1C", "OpenType", unsupported })
            {
                var stream = MiniPdf.Stream($"/Subtype /{subtype}", ((char)data).ToString());
                using var doc = StructureDocuments.Open($"/BaseFont /{name} /FontDescriptor << /FontFile3 4 0 R >>", stream);
                if (PdfAFontFacts.IsStandard(doc.Objects, doc.Catalog) != (subtype == unsupported))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A Type 1 or recognized compact program replaces a standard font. A TrueType file does not turn into a Type 1 replacement.</summary>
    [Test]
    public void AStandardFontNameIsNotEnoughWhenAProgramIsEmbedded() =>
        Gen.Select(Gen.OneOf("missing", "Courier", "Other"), Gen.OneOf("none", "empty", "FontFile", "FontFile2", "FontFile3"), Gen.OneOf("Type1C", "OpenType", "Unknown"))
            .Sample(
                static (name, key, subtype) =>
                {
                    var descriptor = key switch { "none" => string.Empty, "empty" => "/FontDescriptor << >>", _ => $"/FontDescriptor << /{key} 4 0 R >>" };
                    using var doc = StructureDocuments.Open($"{(name == "missing" ? string.Empty : $"/BaseFont /{name}")} {descriptor}", MiniPdf.Stream($"/Subtype /{subtype}", string.Empty));
                    var program = PdfAFontFacts.FirstProgram(doc.Catalog.GetDictionary(KnownName.FontDescriptor));
                    return (program is not null) == (key is not ("none" or "empty"))
                        && PdfAFontFacts.IsStandard(doc.Objects, doc.Catalog) == (name == "Courier" && key != "FontFile" && (key != "FontFile3" || subtype == "Unknown"));
                },
                iter: FuzzInputs.CombinedCases);
}
