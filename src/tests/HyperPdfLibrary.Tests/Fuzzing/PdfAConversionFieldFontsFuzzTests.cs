// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which default appearance font a conversion must be able to embed.</summary>
public sealed class PdfAConversionFieldFontsFuzzTests
{
    /// <summary>Field parent cycle.</summary>
    private const string Cycle = "cycle";

    /// <summary>A field using a named font may keep an embedded program even when no substitute exists for its face.</summary>
    [Test]
    public void EmbeddedFieldFontsDoNotNeedASubstitute() =>
        Gen.OneOf("CustomRoman", "CustomSans").Sample(static face =>
        {
            foreach (var embedded in new[] { true, false })
            {
                var descriptor = embedded ? "/FontDescriptor << /FontFile 4 0 R >>" : string.Empty;
                using var doc = StructureDocuments.Open(
                    $"/DA (/F 1 Tf) /DR << /Font << /F << /Subtype /Type1 /BaseFont /{face} {descriptor} >> >> >>",
                    "<< /Length 1 >>\nstream\nx\nendstream");
                using var budget = FuzzInputs.Budget();
                var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
                var widget = new ResolvedWidget(0, 0, doc.Catalog, default, doc.Catalog, default, default, default);
                if (PdfAConversionFieldFonts.CannotEmbedFont(session, doc.Catalog, widget) == embedded)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A widget's appearance overrides the field, its ancestors and the form. A missing or malformed font selection is not a missing font program.</summary>
    [Test]
    public void TheNearestAppearanceSelectsTheFont() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("widget", "field", "parent", "form", Cycle)),
            Gen.Const(shape.Pick("/F 1 Tf", "q", "1 Tf", "/ 1 Tf", string.Empty)),
            Gen.Const(shape.Pick("missing", "empty", "other", "standard", "embedded"))))
            .Sample(
                static (source, setting, font) =>
                {
                    const int widget = 4;
                    const int field = 5;
                    var entry = $"/DA ({setting})";
                    var named = font == "standard" ? "/Helvetica" : "/Unprovided";
                    var descriptor = font == "embedded" ? "/FontDescriptor << /FontFile 7 0 R >>" : string.Empty;
                    var resources = font switch
                    {
                        "missing" => string.Empty,
                        "empty" => "/DR << /Font << >> >>",
                        _ => $"/DR << /Font << /F << /Subtype /Type1 /BaseFont {named} {descriptor} >> >> >>",
                    };
                    using var doc = StructureDocuments.Open(
                        $"{resources} {(source == "form" ? entry : string.Empty)}",
                        $"<< {(source == "widget" ? entry : string.Empty)} >>",
                        $"<< /Parent 6 0 R {(source == "field" ? entry : string.Empty)} >>",
                        $"<< {(source == "parent" ? entry : string.Empty)} {(source == Cycle ? "/Parent 5 0 R" : string.Empty)} >>",
                        "<< /Length 1 >>\nstream\nx\nendstream");
                    using var budget = FuzzInputs.Budget();
                    var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
                    var item = new ResolvedWidget(0, 0, StructureDocuments.Dictionary(doc, widget), default, StructureDocuments.Dictionary(doc, field), default, default, default);
                    return PdfAConversionFieldFonts.CannotEmbedFont(session, doc.Catalog, item) == (setting == "/F 1 Tf" && source != Cycle && font == "other");
                },
                iter: FuzzInputs.CombinedCases);
}
