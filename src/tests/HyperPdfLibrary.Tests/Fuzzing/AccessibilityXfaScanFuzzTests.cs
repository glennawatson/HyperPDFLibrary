// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks dynamic rendering requests in a single XDP stream and in named configuration packets.</summary>
public sealed class AccessibilityXfaScanFuzzTests
{
    /// <summary>Only the configuration of a part-one file counts. Later sibling elements must still be inspected.</summary>
    /// <param name="xfa">The catalog's XFA entry.</param>
    /// <param name="config">Whether the entry supplies the configuration.</param>
    [Test]
    [Arguments("4 0 R", true)]
    [Arguments("[(config) 4 0 R]", true)]
    [Arguments("[(template) 4 0 R]", false)]
    [Arguments("true", false)]
    public void DynamicRequestCanFollowAStaticRequest(string xfa, bool config) =>
        Gen.Select(Gen.Bool, Gen.OneOf(1, PdfUaClaim.Part2), Gen.Bool).Sample((dynamic, part, damaged) =>
        {
            var xml = damaged ? "<config><" : $"<config><dynamicRender>forbidden</dynamicRender><dynamicRender>{(dynamic ? " required " : "optional")}</dynamicRender></config>";
            using var document = StructureDocuments.Open($"/AcroForm << /XFA {xfa} >>", MiniPdf.Stream(string.Empty, xml));
            using var budget = FuzzInputs.Budget();
            var pools = new ScratchPools();
            var findings = AccessibilityFindingCollection.Rent(pools);
            AccessibilityXfaScan.Run(document, part, findings, budget.Token);
            var found = findings.Findings.Exists(static row => row.Code == PdfAccessibilityCode.DynamicXfaForm);
            AccessibilityFindingCollection.Release(pools, findings);
            return found == (config && dynamic && !damaged && part == PdfUaClaim.Part1);
        });
}
