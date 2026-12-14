// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks direct and reference-based 3D artwork and named colour spaces in page resources.</summary>
public sealed class PdfAThreeDChecksFuzzTests
{
    /// <summary>Only a 3D annotation pointing to a 3D stream visits its colour space. Multiple visits through a reference count once.</summary>
    [Test]
    public void AnnotationAndStreamMustBothBeThreeDimensional() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf("/C", "[/C]", "[/CalGray << >>]", "null")).Sample(static (annot, wrapped, typed, space) =>
        {
            const int asset = 4;
            using var doc = StructureDocuments.Open(
                $"/Subtype /{(annot ? "3D" : "Text")} /3DD {(wrapped ? "<< /Type /3DRef /3DD 4 0 R >>" : "4 0 R")} /ColorSpace << /C /DeviceRGB >>",
                MiniPdf.Stream($"/Type /{(typed ? "3D" : "Unknown")} /ColorSpace {space}", string.Empty));
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            var scope = new PdfAColourResourceScope(doc.Catalog, null);
            PdfAThreeDChecks.Visit(state, doc.Catalog, scope);
            PdfAThreeDChecks.Visit(state, doc.Catalog, scope);
            return state.Visited.Contains(new(new PdfObjectId(asset, 0), PdfAVisitKind.ThreeDStream, 0)) == (annot && typed);
        });
}
