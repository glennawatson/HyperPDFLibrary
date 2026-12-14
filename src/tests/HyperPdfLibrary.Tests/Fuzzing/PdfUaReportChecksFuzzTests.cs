// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.PdfUa;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the PDF/UA report preserves page locations and ignores unknown accessibility codes.</summary>
public sealed class PdfUaReportChecksFuzzTests
{
    /// <summary>The missing title maps to the title rule in both parts; a code outside the table is not a requirement.</summary>
    [Test]
    public void OnlyMappedRequirementsKeepTheirPage() =>
        Gen.Select(Gen.Int, Gen.OneOf(PdfUaClaim.Part1, PdfUaClaim.Part2), Gen.Int[1, int.MaxValue]).Sample(static (page, part, unknown) =>
        {
            List<PdfUaFinding> findings = [];
            PdfUaReportChecks.AddFindings(part, [new((PdfAccessibilityCode)(-unknown), string.Empty, page, null), new(PdfAccessibilityCode.NoTitle, string.Empty, page, null)], findings);
            return findings is [var finding] && finding == new PdfUaFinding(PdfUaRequirement.Title, page);
        });
}
