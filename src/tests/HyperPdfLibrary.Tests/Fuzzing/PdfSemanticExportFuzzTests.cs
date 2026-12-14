// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that HTML, Markdown and JSON all preserve the text and page identity of a composed report.</summary>
public sealed class PdfSemanticExportFuzzTests
{
    /// <summary>How many reports and export configurations to sample.</summary>
    private const int Samples = 12;

    /// <summary>Export options affect anchors and geometry but never remove the body or expose unescaped HTML.</summary>
    /// <param name="cancellationToken">Cancels export.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task FormatsRetainGeneratedReport(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).SampleAsync(
            async (tagged, anchors, geometry, id) =>
            {
                var label = $"Market{id:X2}";
                using var document = SemanticExportDocument.Create(tagged, label, cancellationToken);
                var options = PdfSemanticExportOptions.Default with { IncludePageAnchors = anchors, IncludeGeometry = geometry, IncludeArtifacts = geometry };
                await using var html = new StringWriter();
                await using var markdown = new StringWriter();
                await using var json = new MemoryStream();
                await PdfSemanticExport.WriteHtmlAsync(document, html, options, cancellationToken);
                await PdfSemanticExport.WriteMarkdownAsync(document, markdown, options, cancellationToken);
                await PdfSemanticExport.WriteJsonAsync(document, json, options, cancellationToken);
                var page = PdfReadingStructure.Read(document, 0, cancellationToken);
                await Assert.That(PdfSemanticExport.ToHtml(page, options)).Contains(label);
                await Assert.That(PdfSemanticExport.ToMarkdown(page, options)).Contains(label);
                await Assert.That(html.ToString()).Contains("Fish &amp; chips &lt;fresh&gt;");
                await Assert.That(markdown.ToString()).Contains($"Closing {label}");
                await Assert.That(markdown.ToString().Contains("id=\"page-1\"", StringComparison.Ordinal)).IsEqualTo(anchors);
                using var parsed = JsonDocument.Parse(json.ToArray());
                await Assert.That(parsed.RootElement.GetProperty("version").GetInt32()).IsEqualTo(PdfSemanticExport.JsonVersion);
                var pages = parsed.RootElement.GetProperty("pages");
                await Assert.That(pages.GetArrayLength()).IsEqualTo(document.PageCount);
                await Assert.That(pages[0].GetRawText()).Contains(label);
                await Assert.That(pages[0].GetRawText().Contains("\"bounds\"", StringComparison.Ordinal)).IsEqualTo(geometry);
            },
            iter: Samples);
}
