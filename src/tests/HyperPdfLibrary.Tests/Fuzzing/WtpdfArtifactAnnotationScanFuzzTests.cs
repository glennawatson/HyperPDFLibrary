// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when annotations referenced by structure are artifacts rather than tagged content.</summary>
public sealed class WtpdfArtifactAnnotationScanFuzzTests
{
    /// <summary>The page cannot display the annotation.</summary>
    private const int NoView = 32;

    /// <summary>The annotation can become visible when the pointer moves.</summary>
    private const int ToggleNoView = 256;

    /// <summary>Visibility flags apply to every annotation. A printer's mark or a zero-size widget must also be an artifact even when visible.</summary>
    [Test]
    public void VisibleAnnotationsAreJudgedByTheirSubtypeAndRectangle() =>
        Gen.Short.Sample(static coordinate =>
        {
            foreach (var flags in new[] { 0, 1, NoView, NoView | ToggleNoView })
            {
                var rect = string.Create(CultureInfo.InvariantCulture, $"[{coordinate} {coordinate} {coordinate} {coordinate}]");
                using var doc = StructureDocuments.Open(
                    $"/P << /F {flags} /Subtype /PrinterMark >> /V << /F {flags} /Subtype /Widget /Rect {rect} >> /K << /F {flags} /Subtype /Link >> /A << /F {flags} /Subtype /Widget >>");
                var catalog = doc.Catalog;
                var hidden = flags is 1 or NoView;
                if (!WtpdfArtifactAnnotationScan.MustBeArtifact(catalog.GetDictionary(KnownName.P)!)
                    || !WtpdfArtifactAnnotationScan.MustBeArtifact(catalog.GetDictionary(KnownName.V)!)
                    || WtpdfArtifactAnnotationScan.MustBeArtifact(catalog.GetDictionary(KnownName.K)!) != hidden
                    || WtpdfArtifactAnnotationScan.MustBeArtifact(catalog.GetDictionary(KnownName.A)!) != hidden)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Translating a point does not give it a size. A line with either a width or a height does have size.</summary>
    [Test]
    public void WidgetSizeRequiresBothDimensionsToVanish() =>
        Gen.Select(Gen.Short, Gen.Short, Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (x, y, width, height, complete) =>
            {
                var rectangle = complete ? string.Create(CultureInfo.InvariantCulture, $"[{x} {y} {x + (width ? 1 : 0)} {y + (height ? 1 : 0)}]") : "[]";
                using var doc = StructureDocuments.Open($"/Rect {rectangle}");
                return WtpdfArtifactAnnotationScan.HasNoSize(doc.Catalog) == (complete && !width && !height);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Only an object tagged as content and actually on the page is judged by its flags, type and geometry.</summary>
    [Test]
    public void OnlyPageContentCanViolateTheArtifactRule() =>
        Gen.Select(
            Gen.OneOf(0, 1, NoView, NoView | ToggleNoView),
            Gen.OneOf("PrinterMark", "Link", "Widget"),
            Gen.Bool,
            Gen.OneOf(0, 1, -1),
            Gen.OneOf("null", "[]", "[0 0 0 1]", "[0 0 1 0]", "[0 0 0 0]"))
            .Sample(
                static (flags, type, onPage, placement, rectangle) =>
                {
                    using var doc = StructureDocuments.OpenPage(
                        "/StructTreeRoot << /K 4 0 R >>",
                        onPage ? "/Annots [null 7 0 R << >> 6 0 R]" : string.Empty,
                        $"<< /Type /StructElem /S /{(placement < 0 ? "Artifact" : "Div")} /K [5 0 R] >>",
                        $"<< /Type /StructElem /S /{(placement == 0 ? "Artifact" : "Annot")} /P 4 0 R /K [0 << /Type /OBJR /Obj 6 0 R >> << /Type /OBJR /Obj 8 0 R >>] >>",
                        string.Create(CultureInfo.InvariantCulture, $"<< /Type /Annot /Subtype /{type} /F {flags} /Rect {rectangle} >>"),
                        "<< >>",
                        "true");
                    using var budget = FuzzInputs.Budget();
                    List<PdfWtpdfFinding> findings = [];
                    WtpdfArtifactAnnotationScan.Run(doc, PdfStructureTree.Load(doc), findings, budget.Token);
                    var hidden = flags is 1 or NoView || type == "PrinterMark" || (type == "Widget" && rectangle == "[0 0 0 0]");
                    return findings.Count == (hidden && onPage && placement == 1 ? 1 : 0);
                },
                iter: FuzzInputs.CombinedCases);
}
