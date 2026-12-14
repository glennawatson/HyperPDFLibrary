// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that missing font programs are counted once per used font, not once per glyph or named resource.</summary>
public sealed class AccessibilityFontScanFuzzTests
{
    /// <summary>Two distinct fonts can fail the same rule, while an empty document cannot use a font.</summary>
    [Test]
    public void CountsArePerUsedFont() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (empty, first, second) =>
        {
            var page = ConformancePdf.Page();
            page.Resources = "/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> /F2 << /Type /Font /Subtype /Type1 /BaseFont /Times-Roman >> >>";
            page.Content = $"BT {(first ? "/F1 10 Tf (abc) Tj" : string.Empty)} {(second ? "/F2 10 Tf (xyz) Tj" : string.Empty)} ET";
            var bytes = empty ? MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] /Count 0 >>") : page.ToBytes();
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var pools = new ScratchPools();
            var findings = AccessibilityFindingCollection.Rent(pools);
            AccessibilityFontScan.Run(doc, findings, budget.Token);
            var actual = findings.Counts[(int)PdfAccessibilityCode.FontNotEmbedded];
            AccessibilityFindingCollection.Release(pools, findings);
            return actual == (empty ? 0 : (first ? 1 : 0) + (second ? 1 : 0));
        });
}
