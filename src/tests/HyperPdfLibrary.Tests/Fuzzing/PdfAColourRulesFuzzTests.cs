// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how a page colour space can satisfy part 4 without a document output intent.</summary>
public sealed class PdfAColourRulesFuzzTests
{
    /// <summary>A CalRGB transparency group permits device RGB on that page but not elsewhere. An empty output-intent dictionary supplies no profile.</summary>
    [Test]
    public void PageBlendingIsIndependentOfMissingIntentProfiles() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (modern, blend, intents) =>
        {
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                $"/Contents 4 0 R /Group << /S /{(blend ? "Transparency" : "Other")} /CS [/CalRGB << >>] >> /OutputIntents {(intents ? "[<< /S /GTS_PDFA1 >>]" : "[]")}",
                MiniPdf.Stream(string.Empty, "1 0 0 rg"));
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, modern ? PdfALevel.PdfA4 : PdfALevel.PdfA2B, budget.Token);
            PdfAColourRules.Check(context);
            return (context.FailureOf(modern ? PdfARule.DeviceRgbPdfA4 : PdfARule.DeviceRgb) is null) == (modern && blend);
        });
}
