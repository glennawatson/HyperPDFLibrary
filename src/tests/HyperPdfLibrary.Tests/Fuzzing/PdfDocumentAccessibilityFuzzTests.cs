// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares accessibility reads inside an edit with cold and warm reads outside the transaction.</summary>
public sealed class PdfDocumentAccessibilityFuzzTests
{
    /// <summary>Fresh reports account for every page; reading again outside a transaction reuses the report.</summary>
    /// <returns>The asynchronous comparisons.</returns>
    [Test]
    public Task AccessibilityReadsRespectTransactionsAndCancellation() =>
        Gen.Bool.SampleAsync(static async tagged =>
        {
            using var document = PdfDocumentReader.Open(tagged ? EditingTestDocuments.CreateStructured() : CarryTestDocuments.CreateBook(), null);
            using var budget = FuzzInputs.Budget();
            var first = await PdfDocumentAccessibility.GetAccessibilityReportAsync(document, budget.Token);
            await Assert.That(Read(document)).IsSameReferenceAs(first);
            await Assert.That(await PdfDocumentAccessibility.GetAccessibilityReportAsync(document, budget.Token)).IsSameReferenceAs(first);
            using (var edit = PdfDocumentEditing.BeginEdit(document, "Compare the structure in a transaction"))
            {
                var inEdit = await PdfDocumentAccessibility.GetAccessibilityReportAsync(document, budget.Token);
                await Assert.That(inEdit.TotalCount).IsEqualTo(first.TotalCount);
            }

            await budget.CancelAsync();
            await Assert.That(async () => await PdfDocumentAccessibility.GetAccessibilityReportAsync(document, budget.Token)).Throws<OperationCanceledException>();
        });

    /// <summary>Reads through the synchronous entry point.</summary>
    /// <param name="document">The source.</param>
    /// <returns>The reported accessibility issues.</returns>
    private static PdfAccessibilityReport Read(PdfDocument document) => PdfDocumentAccessibility.GetAccessibilityReport(document);
}
