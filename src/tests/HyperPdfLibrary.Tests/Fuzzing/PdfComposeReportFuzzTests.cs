// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks lookup, layout bounds and reporting of strict composition failures.</summary>
public sealed class PdfComposeReportFuzzTests
{
    /// <summary>A report retains the first and last page of each placed block and finds errors at any position.</summary>
    [Test]
    public void ReportDescribesTheActualFragmentsAndDiagnostics() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Enum<PdfComposeSeverity>().Array, Gen.Char['A', 'Z']).Sample(static (page, placed, severities, letter) =>
        {
            var id = $"block-{letter}";
            var block = new PdfLayoutBlock(id, placed ? [new(page, default), new(page + 1, default)] : []);
            var diagnostics = severities.Select((s, i) => new PdfComposeDiagnostic(PdfComposeIssue.ReferenceCycle, s, $"Reference {i}: {letter}") { BlockId = id, PageNumber = page }).ToArray();
            var report = new PdfComposeReport(page + 1, [.. diagnostics.Select(static d => d.Message)]) { Diagnostics = diagnostics, Blocks = [new("first", []), block] };
            var exception = new PdfCompositionException(report);
            var expectedMessage = diagnostics.Length == 0 ? "The composition failed." : $"The composition failed with {diagnostics.Length} notes; the first is: {diagnostics[0].Message}";
            return report.HasErrors == severities.Contains(PdfComposeSeverity.Error) && ReferenceEquals(report.FindBlock(id), block) && report.FindBlock(id.ToUpperInvariant()) is null
                && block.FirstPage == (placed ? page : 0) && block.LastPage == (placed ? page + 1 : 0)
                && exception.Message == expectedMessage && ReferenceEquals(exception.Report, report);
        });

    /// <summary>The standalone exception constructors retain the supplied message and cause without inventing notes.</summary>
    [Test]
    public void DirectExceptionsHaveEmptyReports() =>
        Gen.Char['a', 'z'].Array.Sample(static letters =>
        {
            var message = new string(letters);
            var inner = new InvalidOperationException(message);
            var plain = new PdfCompositionException(message);
            var chained = new PdfCompositionException(message, inner);
            var unspecified = new PdfCompositionException();
            return plain.Message == message && chained.Message == message && ReferenceEquals(chained.InnerException, inner)
                && unspecified.Message == "The composition failed." && plain.Report.PageCount == 0 && chained.Report.Notes.Count == 0 && !unspecified.Report.HasErrors;
        });
}
