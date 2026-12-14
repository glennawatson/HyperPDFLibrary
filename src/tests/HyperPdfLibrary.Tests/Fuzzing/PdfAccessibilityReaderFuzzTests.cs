// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks document-level reports independently of whether the document contains a page.</summary>
public sealed class PdfAccessibilityReaderFuzzTests
{
    /// <summary>An empty page tree yields no page findings, but its catalog is still checked.</summary>
    [Test]
    public void EmptyPageTreeDoesNotSuppressCatalogChecks() =>
        Gen.Bool.Sample(static marked =>
        {
            var bytes = MiniPdf.Build($"<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked {(marked ? "true" : "false")} >> >>", "<< /Type /Pages /Count 0 /Kids [] >>");
            using var doc = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var report = PdfAccessibilityReader.Read(doc, budget.Token);
            return report.Pages.Count == 0 && report.IsMarked == marked;
        });
}
