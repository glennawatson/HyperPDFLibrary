// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the colour walk enters forms, images and Type 3 character programs.</summary>
public sealed class PdfAFormWalkFuzzTests
{
    /// <summary>Isolated groups temporarily select their blending space. Nesting restrictions apply to forms, not to independent images.</summary>
    [Test]
    public void FormAndImageVisitsHaveSeparateIdentities() =>
        Gen.Select(Gen.OneOf("Image", "Form", "PS", "absent"), Gen.Bool, Gen.Bool).Sample(
            static (kind, isolated, deep) =>
            {
                var group = isolated ? "/Group << /S /Transparency /I true /CS /DeviceRGB >>" : string.Empty;
                using var doc = StructureDocuments.Open("/K 4 0 R", kind == "absent" ? "null" : MiniPdf.Stream($"/Subtype /{kind} {group}", "q Q"));
                using var budget = FuzzInputs.Budget();
                var start = deep ? PdfLimits.MaxNesting : 0;
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token)) { FormDepth = start };
                var raw = doc.Catalog.GetRaw(KnownName.K);
                PdfAFormWalk.Paint(state, new(raw, null), default);
                PdfAFormWalk.VisitForm(state, default, default, null);
                return state.CurrentBlendingSpace is null && state.FormDepth == start && state.Visited.Contains(new(raw.AsReference(), PdfAVisitKind.ContentStream, 0)) == (!deep && kind == "Form")
                    && state.Visited.Contains(new(raw.AsReference(), PdfAVisitKind.Image, 0)) == (kind == "Image");
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Character procedure streams are visited once; entries that are not streams do not become procedures.</summary>
    [Test]
    public void GlyphProcedureStreamsCanOverrideFontResources() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (type3, procedures, indirect, own) =>
            {
                var entries = procedures ? "/CharProcs << /A 5 0 R /Other false >>" : string.Empty;
                using var doc = StructureDocuments.Open("/Font 4 0 R", $"<< /Subtype /{(type3 ? "Type3" : "Type1")} {entries} >>", MiniPdf.Stream(own ? "/Resources << >>" : string.Empty, "q Q"));
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
                var raw = doc.Catalog.GetRaw(KnownName.Font);
                var resource = new PdfAResource(indirect ? raw : doc.Catalog.Get(KnownName.Font), null);
                PdfAFormWalk.VisitType3Font(state, resource, default);
                PdfAFormWalk.VisitType3Font(state, resource, default);
                const int glyph = 5;
                return state.Visited.Contains(new(new(glyph, 0), PdfAVisitKind.ContentStream, 0)) == (type3 && procedures)
                    && state.Visited.Contains(new(raw.AsReference(), PdfAVisitKind.Type3Font, 0)) == (type3 && indirect);
            },
            iter: FuzzInputs.CombinedCases);
}
