// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the output-intent requirement for annotation colours.</summary>
public sealed class PdfAAnnotationRulesFuzzTests
{
    /// <summary>Either the interior colour or the outline colour requires an RGB output intent.</summary>
    [Test]
    public void InteriorAndOutlineColoursEachNeedAnIntent() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (interior, outline) =>
        {
            var keys = $"{(interior ? "/IC [1 0 0]" : string.Empty)} {(outline ? "/C [0 1 0]" : string.Empty)}";
            using var doc = StructureDocuments.OpenPage(string.Empty, "/Annots [4 0 R]", $"<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] {keys} >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
            PdfAAnnotationRules.Check(context);
            return (context.FailureOf(PdfARule.AnnotationColorNeedsRgbIntent) is not null) == (interior || outline);
        });
}
