// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which accessibility findings also appear in a Well-Tagged PDF report.</summary>
public sealed class WtpdfReportScanFuzzTests
{
    /// <summary>Recognised findings keep their message and object number; other findings have no WTPDF clause.</summary>
    /// <param name="code">The input accessibility code.</param>
    /// <param name="clause">Its expected clause, or null when not restated.</param>
    [Test]
    [Arguments(PdfAccessibilityCode.FontNotEmbedded, "8.4.5.5")]
    [Arguments(PdfAccessibilityCode.GlyphMissingFromFont, "8.4.5.5")]
    [Arguments(PdfAccessibilityCode.FontNoUnicodeMap, "8.4.5.8")]
    [Arguments(PdfAccessibilityCode.FontUnicodeMapInvalid, "8.4.5.8")]
    [Arguments(PdfAccessibilityCode.NotdefGlyphShown, "8.4.5.9")]
    [Arguments(PdfAccessibilityCode.StructureContainmentViolation, "8.2.4 (ISO/TS 32005 Table 5)")]
    [Arguments(PdfAccessibilityCode.StructureOccurrenceViolation, "8.2.4 (ISO/TS 32005 Table 5)")]
    [Arguments(PdfAccessibilityCode.NoTitle, null)]
    public void RestatedFindingsKeepTheirLocation(PdfAccessibilityCode code, string? clause) =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.String).Sample((number, indirect, message) =>
        {
            PdfObjectId? id = indirect ? new(number + 1, 0) : null;
            PdfAccessibilityReport report = new(default, false, false, null, false, false, false, [], [new(code, message, -1, id)], []);
            List<PdfWtpdfFinding> findings = [];
            WtpdfReportScan.Check(report, findings);
            return clause is null ? findings.Count == 0 : findings is [var finding] && finding == new PdfWtpdfFinding(PdfWtpdfProfile.Reuse, clause, message, id?.Number ?? 0);
        });
}
