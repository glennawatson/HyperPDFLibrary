// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Tests.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that each document export contains each corresponding page export in order.</summary>
public sealed class PdfTextExportFuzzTests
{
    /// <summary>How many sample documents to export.</summary>
    private const int Samples = 8;

    /// <summary>Both formats escape the generated page text and preserve page boundaries.</summary>
    /// <param name="cancellationToken">Cancels page reads and writes.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task StreamsContainPageFragments(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            async (id, tagged) =>
            {
                var label = $"Report{id:X2}";
                using var document = SemanticExportDocument.Create(tagged, label, cancellationToken);
                await using var html = new StringWriter();
                await using var markdown = new StringWriter();
                await PdfTextExport.WriteHtmlAsync(document, html, cancellationToken);
                await PdfTextExport.WriteMarkdownAsync(document, markdown, cancellationToken);
                var htmlPages = html.ToString();
                var markdownPages = markdown.ToString();
                await Assert.That(htmlPages).Contains("&lt;fresh&gt;");
                await Assert.That(markdownPages).Contains("\n---\n");
                var htmlOffset = 0;
                var markdownOffset = 0;
                for (var index = 0; index < document.PageCount; index++)
                {
                    var page = await PdfDocumentText.GetTextPageAsync(document, index, cancellationToken);
                    var htmlFragment = PdfTextExport.ToHtml(page);
                    var markdownFragment = PdfTextExport.ToMarkdown(page);
                    await Assert.That(htmlFragment).Contains(label);
                    var htmlMatch = htmlPages.IndexOf(htmlFragment, htmlOffset, StringComparison.Ordinal);
                    var markdownMatch = markdownPages.IndexOf(markdownFragment, markdownOffset, StringComparison.Ordinal);
                    await Assert.That(htmlMatch).IsGreaterThanOrEqualTo(htmlOffset);
                    await Assert.That(markdownMatch).IsGreaterThanOrEqualTo(markdownOffset);
                    htmlOffset = htmlMatch + htmlFragment.Length;
                    markdownOffset = markdownMatch + markdownFragment.Length;
                }
            },
            iter: Samples);
}
