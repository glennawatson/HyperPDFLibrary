// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks transparency from patterns, images and annotation states when the page itself has no transparency group.</summary>
public sealed class PdfATransparencyUseFuzzTests
{
    /// <summary>A form XObject.</summary>
    private const string Form = "form";

    /// <summary>Painting a form or image under a transparent fill counts even without transparent content inside it. An unreadable form has no visible content.</summary>
    [Test]
    public void XObjectsUseThePaintingAlphaFirst() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("Image", "Form", "Other")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Byte)).Sample(static (subtype, alpha, closed, value) =>
        {
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Resources << /XObject << /Object 5 0 R >> /ExtGState << /G << /ca 0.5 >> >> >> /Contents 4 0 R",
                MiniPdf.Stream(string.Empty, $"{(alpha ? "/G gs " : string.Empty)}/Object Do"),
                MiniPdf.Stream($"/Subtype /{subtype}", string.Empty));
            if (closed)
            {
                const int number = 5;
                var stream = PdfAFontStreamsFuzzTests.ClosedStream(value);
                stream.Dictionary.Set(KnownName.Subtype, PdfValue.FromName(doc.Objects.Names.Intern(System.Text.Encoding.ASCII.GetBytes(subtype))));
                StoreEditing.Replace(doc.Objects, new(number, 0), PdfValue.FromStream(stream));
            }

            using var budget = FuzzInputs.Budget();
            return PdfATransparencyUse.PageUses(new(doc, PdfALevel.PdfA4, budget.Token), PdfDocumentPages.GetPage(doc, 0)) == (alpha && subtype is "Image" or "Form");
        });

    /// <summary>A transparent group in an annotation's appearance counts even if it is a nondefault state. A blend mode on the annotation counts without an appearance.</summary>
    [Test]
    public void TransparencyInAnnotationStatesCounts() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (nested, group, blend, valid) =>
        {
            var value = valid ? "4 0 R" : "0";
            var appearance = nested ? $"<< /Off null /On {value} >>" : value;
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                $"/Resources << >> /Annots [null << /BM /{(blend ? "Multiply" : "Normal")} /AP << /N {appearance} >> >>]",
                MiniPdf.Stream($"/Subtype /Form /Group << /S /{(group ? "Transparency" : "Unrelated")} >>", "q Q"));
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA4, budget.Token);
            return PdfATransparencyUse.PageUses(context, PdfDocumentPages.GetPage(doc, 0)) == (blend || (valid && group));
        });

    /// <summary>Only tiling cells draw content. A nested image with a soft mask can make either a tiling cell or a form transparent.</summary>
    [Test]
    public void OnlyPaintedPatternsAndImagesContribute() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("tiling", "shading", Form, "missing")),
            Gen.Const(shape.Pick("none", "mask", "data")),
            Gen.Const(shape.Flag()))).Sample(static (kind, mask, own) =>
        {
            const string images = "/XObject << /Im 6 0 R >>";
            var target = kind == Form ? "/F Do" : $"/Pattern cs /{(kind == "missing" ? "Unused" : "P")} scn 0 0 2 2 re f";
            const string resources = "/XObject << /F 5 0 R /Im 6 0 R >> /Pattern << /P 5 0 R >>";
            var dictionary = kind switch { Form => "/Subtype /Form", "shading" => "/PatternType 2", _ => "/PatternType 1" };
            var imageMask = mask switch { "mask" => "/SMask 7 0 R", "data" => "/SMaskInData 1", _ => string.Empty };
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                $"/Contents 4 0 R /Resources << {resources} >>",
                MiniPdf.Stream(string.Empty, target),
                MiniPdf.Stream($"{dictionary} {(own ? $"/Resources << {images} >>" : string.Empty)}", "/Im Do"),
                MiniPdf.Stream($"/Subtype /Image {imageMask}", "x"),
                MiniPdf.Stream(string.Empty, "x"));
            using var budget = FuzzInputs.Budget();
            return PdfATransparencyUse.PageUses(new(doc, PdfALevel.PdfA4, budget.Token), PdfDocumentPages.GetPage(doc, 0)) == (kind is "tiling" or Form && mask != "none");
        });
}
