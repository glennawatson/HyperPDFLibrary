// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when the normal appearance is a stream and when it must be a dictionary of button states.</summary>
public sealed class PdfAAppearanceRulesFuzzTests
{
    /// <summary>Only a button with one normal appearance needs at least one stream in its state dictionary. Parent links supply the field type.</summary>
    [Test]
    public void InheritedButtonsRequireAnAppearanceStateStream() =>
        Gen.Select(Gen.OneOf("/Btn", "/Tx", "null", "cycle"), Gen.OneOf("<< >>", "<< /Off 0 >>", "<< /Off 0 /Yes 5 0 R >>", "5 0 R"), Gen.Bool, Gen.Bool)
            .Sample(static (fieldType, normal, extra, action) =>
            {
                using var doc = StructureDocuments.OpenPage(
                    string.Empty,
                    "/Annots [4 0 R]",
                    $"<< /Subtype /Widget /Parent 6 0 R /AP << /N {normal} {(extra ? "/R 5 0 R" : string.Empty)} >> {(action ? "/A << >>" : "/AA << >>")} >>",
                    MiniPdf.Stream("/Subtype /Form", string.Empty),
                    fieldType == "cycle" ? "<< /Parent 4 0 R >>" : $"<< /FT {fieldType} >>");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                PdfAAppearanceRules.Check(context);
                var button = fieldType == "/Btn";
                return (context.FailureOf(PdfARule.AnnotationOnlyNormalAppearance) is not null) == extra
                    && (context.FailureOf(PdfARule.AnnotationNormalAppearanceStream) is null) == (extra || button || normal == "5 0 R")
                    && (context.FailureOf(PdfARule.AnnotationButtonAppearanceDictionary) is null) == (extra || !button || normal.StartsWith("<< /Off 0 /Yes", StringComparison.Ordinal))
                    && (context.FailureOf(PdfARule.WidgetAction) is not null) == action;
            });
}
