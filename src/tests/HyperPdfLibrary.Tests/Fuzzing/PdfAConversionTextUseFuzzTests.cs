// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font use through both single and state-based normal appearances.</summary>
public sealed class PdfAConversionTextUseFuzzTests
{
    /// <summary>The page can be empty while the annotation shows text. Invisible text still identifies its font, without naming a visible code.</summary>
    [Test]
    public void AppearanceStatesRecordTheirOwnVisibleCodes() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (nested, invisible, formFont) =>
        {
            const string resources = "/Resources << /Font << /F 5 0 R >> >>";
            var entry = nested ? "<< /Off null /On 4 0 R >>" : "4 0 R";
            var operators = $"q 0 0 1 1 re W n /P BMC BT /F 12 Tf {(invisible ? "3" : "0")} Tr (A) Tj ET EMC Q";
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                $"/Annots [null << >> << /AP << /N {entry} >> >>] {(formFont ? string.Empty : resources)}",
                MiniPdf.Stream($"/Subtype /Form /BBox [0 0 30 30] {(formFont ? resources : string.Empty)}", operators),
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            using var budget = FuzzInputs.Budget();
            var uses = PdfAConversionTextUse.Collect(new(doc, PdfALevel.PdfA2B, [], budget.Token));
            return uses?.Values.SingleOrDefault() is { } codes && codes.Invisible == invisible && (invisible ? codes.Visible.Count == 0 : codes.Visible.SetEquals(['A']));
        });
}
