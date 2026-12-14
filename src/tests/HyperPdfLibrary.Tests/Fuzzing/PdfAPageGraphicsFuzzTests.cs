// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the raw page boxes and the streams reached through a 3D annotation.</summary>
public sealed class PdfAPageGraphicsFuzzTests
{
    /// <summary>The minimum legal page extent.</summary>
    private const string Minimum = "3";

    /// <summary>The maximum legal page extent.</summary>
    private const string Maximum = "14400";

    /// <summary>The 3D stream subtype is checked only for a typed stream reached directly or through a 3DRef dictionary. Each page extent is checked separately.</summary>
    [Test]
    public void ReferencedThreeDDataAndPageBoundsAreIndependent() =>
        Gen.Select(
            Gen.OneOf("4 0 R", "<< /Type /3DRef /3DD 4 0 R >>", "<< /Type /Other /3DD 4 0 R >>", "null"),
            Gen.OneOf("U3D", "PRC", "Unknown"),
            Gen.Bool,
            Gen.OneOf("1", Minimum, Maximum, "14401"),
            Gen.OneOf("1", Minimum, Maximum, "14401")).Sample(static (data, format, typed, width, height) =>
        {
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                $"/Annots [<< /Subtype /3D /3DD {data} >>] /Contents 5 0 R /CropBox [0 0 {width} {height}]",
                MiniPdf.Stream($"/Type /{(typed ? "3D" : "Other")} /Subtype /{format}", string.Empty),
                "[]");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA4E, budget.Token);
            PdfAPageGraphics.Check(new(context), PdfDocumentPages.GetPage(doc, 0));
            var usesStream = data.StartsWith('4') || data.Contains("/3DRef", StringComparison.Ordinal);
            return (context.FailureOf(PdfARule.ThreeDStreamSubtype) is not null) == (usesStream && typed && format == "Unknown")
                && (context.FailureOf(PdfARule.BoundingBoxSize) is null) == (width is Minimum or Maximum && height is Minimum or Maximum);
        });
}
