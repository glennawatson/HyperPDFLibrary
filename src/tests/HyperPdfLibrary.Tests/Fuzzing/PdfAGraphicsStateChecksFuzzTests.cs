// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks named halftones and rendering intents selected in graphics-state dictionaries.</summary>
public sealed class PdfAGraphicsStateChecksFuzzTests
{
    /// <summary>An undefined halftone name.</summary>
    private const string PrivateHalftone = "/Private";

    /// <summary>A process, default or spot colourant has different transfer requirements in a type 5 halftone. Shared child halftones are read once.</summary>
    [Test]
    public void HalftoneColourantsApplyTheirOwnTransferRules() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("Cyan", "Spot", "Default")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick("1", "7", "null")),
            Gen.Const(shape.Flag())))
            .Sample(static (colourant, transfer, modern, type, explicitFill) =>
            {
                var child = $"<< /HalftoneType {type} /HalftoneName (custom) {(transfer ? "/TransferFunction /Identity" : string.Empty)} >>";
                var fill = explicitFill ? "/op false" : string.Empty;
                using var doc = StructureDocuments.Open($"/HT << /HalftoneType 5 /{colourant} 4 0 R /Again 4 0 R >> /OP true {fill} /OPM 1 /Font [<< >> 1]", child);
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, modern ? PdfALevel.PdfA4 : PdfALevel.PdfA2B, budget.Token));
                var paint = PdfAGraphicsStateChecks.Apply(state, new(PdfValue.FromDictionary(doc.Catalog), null), default);
                return paint.OverprintStroke && paint.OverprintFill != explicitFill && paint.OverprintMode == 1 && !paint.Font.Raw.IsNull
                    && (state.Context.FailureOf(PdfARule.HalftoneType) is null) == (type == "1")
                    && (state.Context.FailureOf(PdfARule.HalftoneTransfer) is null) == (modern || colourant == "Default" || (colourant == "Spot") == transfer);
            });

    /// <summary>An indirect graphics state is checked the first time it is applied, and visited once.</summary>
    [Test]
    public void IndirectGraphicsStatesAreVisitedOnce() =>
        Gen.Bool.Sample(
            static modern =>
            {
                const int stateObject = 4;
                using var doc = StructureDocuments.Open(string.Empty, $"<< /HT {PrivateHalftone} >>");
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, modern ? PdfALevel.PdfA4 : PdfALevel.PdfA2B, budget.Token));
                var resource = new PdfAResource(PdfValue.FromReference(new(stateObject, 0)), null);
                _ = PdfAGraphicsStateChecks.Apply(state, resource, default);
                _ = PdfAGraphicsStateChecks.Apply(state, resource, default);
                return state.Context.FailureOf(PdfARule.HalftoneType) is not null && state.Visited.Count == 1;
            },
            iter: 1 + 1);

    /// <summary>Only Default is an allowed named halftone. The distinct rendering intent names are case sensitive.</summary>
    [Test]
    public void NamedHalftonesAndRenderingIntentsAreCheckedSeparately() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("/Default", PrivateHalftone, "null")),
            Gen.Const(shape.Pick("/RelativeColorimetric", "/AbsoluteColorimetric", "/Perceptual", "/Saturation", "/saturation", "0"))))
            .Sample(static (halftone, intent) =>
            {
                using var doc = StructureDocuments.Open($"/HT {halftone} /RI {intent}");
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
                _ = PdfAGraphicsStateChecks.Apply(state, new(PdfValue.FromDictionary(doc.Catalog), null), default);
                return (state.Context.FailureOf(PdfARule.HalftoneType) is not null) == (halftone == PrivateHalftone)
                    && (state.Context.FailureOf(PdfARule.HalftoneName) is not null) == (halftone == PrivateHalftone)
                    && (state.Context.FailureOf(PdfARule.RenderingIntentName) is not null) == (intent == "/saturation");
            });
}
