// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the name and automatic state of default and alternate optional-content configurations.</summary>
public sealed class AccessibilityOptionalContentScanFuzzTests
{
    /// <summary>Only a real alternate configuration makes names mandatory. Every state entry is checked independently.</summary>
    [Test]
    public void AlternateConfigurationsMakeNamesMandatory() =>
        Gen.Select(Gen.OneOf(0, PdfUaClaim.Part1, PdfUaClaim.Part2), Gen.Bool, Gen.Bool, Gen.OneOf("()", "(visible)", "/invalid"), Gen.Bool).Sample(static (part, array, alternate, name, automatic) =>
        {
            var config = $"<< /Name {name} /AS {(automatic ? "[]" : "null")} >>";
            var configs = array ? $"/Configs [true {(alternate ? config : string.Empty)}]" : string.Empty;
            using var doc = StructureDocuments.Open($"/OCProperties << /D {config} {configs} >>");
            using var budget = FuzzInputs.Budget();
            var pools = doc.Objects.ScratchPools;
            var findings = AccessibilityFindingCollection.Rent(pools);
            AccessibilityOptionalContentScan.Run(doc.Catalog, part, findings, budget.Token);
            var names = findings.Counts[(int)PdfAccessibilityCode.OptionalContentNameMissing];
            var states = findings.Counts[(int)PdfAccessibilityCode.OptionalContentAutomaticState];
            AccessibilityFindingCollection.Release(pools, findings);
            var total = 1 + (array && alternate ? 1 : 0);
            return names == (part != 0 && array && alternate && name != "(visible)" ? total : 0) && states == (part != 0 && automatic ? total : 0);
        });
}
