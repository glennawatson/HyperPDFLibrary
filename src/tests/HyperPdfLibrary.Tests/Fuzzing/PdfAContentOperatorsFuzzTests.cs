// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how named patterns and marked-content properties use the graphics resource scope.</summary>
public sealed class PdfAContentOperatorsFuzzTests
{
    /// <summary>A selected pattern space applies only to its paint channel. Missing operands and missing resource names have different diagnostics.</summary>
    [Test]
    public void PatternSelectionChangesOnlyTheRequestedChannel() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (stroke, named, exists, select) =>
        {
            using var doc = StructureDocuments.Open($"/Pattern << {(exists ? "/P << /PatternType 2 >>" : string.Empty)} >>");
            using var budget = FuzzInputs.Budget();
            var walk = new PdfAGraphicsWalk(new(doc, PdfALevel.PdfA2B, budget.Token));
            var state = new PdfAContentState(new(doc.Catalog, true, false, true, null), PdfAGraphicsSnapshot.Initial, "operators");
            PdfAContentOperators.Apply(walk, state, stroke ? ContentOperator.SetStrokeColorSpace : ContentOperator.SetFillColorSpace, new(default, select ? KnownName.Pattern : default(PdfName)));
            var name = named ? doc.Objects.Names.Intern("P"u8) : default;
            PdfAContentOperators.Apply(walk, state, stroke ? ContentOperator.SetStrokeColorN : ContentOperator.SetFillColorN, new(default, name));
            PdfAContentOperators.Apply(walk, state, ContentOperator.MarkPointProperties, new(default, name));
            var original = state.Graphics with { ProcessColor = false };
            state.Graphics = original;
            PdfAContentOperators.Apply(walk, state, stroke ? ContentOperator.SetStrokeColorSpace : ContentOperator.SetFillColorSpace, new(default, KnownName.DeviceGray));
            return state.Graphics == original && state.Graphics.StrokePattern == (stroke && select && named && exists) && state.Graphics.FillPattern == (!stroke && select && named && exists)
                && (walk.Context.FailureOf(PdfARule.ContentUndefinedResources) is not null) == named;
        });
}
