// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Export;

/// <summary>Checks the semantic export of tagged documents to Markdown, HTML and JSON.</summary>
public sealed partial class PdfSemanticExportTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 500F;

    /// <summary>The span of the merged cell.</summary>
    private const int BothColumns = 2;

    /// <summary>The text of the running header.</summary>
    private const string HeaderText = "Running header";

    /// <summary>The web address the report links to.</summary>
    private const string Site = "https://example.com/a?b=1&c=2";

    /// <summary>Headings, lists, links and simple tables become their Markdown forms, and the running header is left out.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MarkdownKeepsStructure()
    {
        var markdown = await ExportAsync(static (d, w) => PdfSemanticExport.WriteMarkdownAsync(d, w, null, CancellationToken.None));

        await Assert.That(markdown).Contains("<a id=\"page-1\"></a>");
        await Assert.That(markdown).Contains("# Quarterly report");
        await Assert.That(markdown).Contains("- First point");
        await Assert.That(markdown).Contains($"See [the site](<{Site}>).");
        await Assert.That(markdown).Contains("| Item | Cost |");
        await Assert.That(markdown).Contains("colspan=\"2\"");
        await Assert.That(markdown).DoesNotContain(HeaderText);
    }

    /// <summary>HTML uses semantic elements, escapes text and addresses, and gives merged cells their spans.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HtmlIsSemanticAndEscaped()
    {
        var html = await ExportAsync(static (d, w) => PdfSemanticExport.WriteHtmlAsync(d, w, null, CancellationToken.None));

        await Assert.That(html).Contains("<h1 lang=\"en\">Quarterly report</h1>");
        await Assert.That(html).Contains("<ul>");
        await Assert.That(html).Contains("<a href=\"https://example.com/a?b=1&amp;c=2\">the site</a>");
        await Assert.That(html).Contains("Fish &amp; chips &lt;b&gt;");
        await Assert.That(html).Contains("<th");
        await Assert.That(html).Contains("colspan=\"2\"");
        await Assert.That(html).DoesNotContain(HeaderText);
    }

    /// <summary>Page furniture is written when asked for.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ArtifactsAreWrittenOnRequest()
    {
        var options = new PdfSemanticExportOptions { IncludeArtifacts = true };

        var html = await ExportAsync((d, w) => PdfSemanticExport.WriteHtmlAsync(d, w, options, CancellationToken.None));

        await Assert.That(html).Contains(HeaderText);
    }

    /// <summary>The JSON model has its version, each node's role and origin, table positions, and the link's address.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task JsonHasTheVersionedModel()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true), null);
        await using var stream = new MemoryStream();

        await PdfSemanticExport.WriteJsonAsync(document, stream, null, CancellationToken.None);
        using var json = JsonDocument.Parse(stream.ToArray());
        var root = json.RootElement;
        var page = root.GetProperty("pages")[0];
        var text = Encoding.UTF8.GetString(stream.ToArray());

        await Assert.That(root.GetProperty("version").GetInt32()).IsEqualTo(PdfSemanticExport.JsonVersion);
        await Assert.That(page.GetProperty("origin").GetString()).IsEqualTo("tagged");
        await Assert.That(text).Contains("{\"role\":\"heading\",\"origin\":\"tagged\",\"text\":\"Quarterly report\"");
        await Assert.That(text).Contains("\"columnSpan\":2");
        await Assert.That(text).Contains("\"bounds\":[");
        await Assert.That(text).DoesNotContain(HeaderText);
    }

    /// <summary>An untagged document keeps the structure the reader infers: the heading, the list and the table.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UntaggedDocumentsKeepInferredStructure()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(false), null);
        await using var writer = new StringWriter();

        await PdfSemanticExport.WriteMarkdownAsync(document, writer, null, CancellationToken.None);
        var markdown = writer.ToString();

        await Assert.That(markdown).Contains("# Quarterly report");
        await Assert.That(markdown).Contains("First point");
        await Assert.That(markdown).DoesNotContain(HeaderText);
    }

    /// <summary>An untagged footer that repeats with only its numbers changed is left out as page furniture.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NumberedFootersAreFurniture()
    {
        var creator = CompositionKit.CreateCreator(false);
        PdfBlock[] blocks = [PdfParagraph.Of("First body."), PdfPageBreak.Instance, PdfParagraph.Of("Second body."), PdfPageBreak.Instance, PdfParagraph.Of("Third body.")];
        var footer = PdfRunningContent.Of(new([new PdfField(PdfFieldKind.PageNumber), new PdfRun(" of 2026 report")]));
        var section = new PdfSection(blocks) { Setup = CompositionKit.CreateSetup(PageHeight), Footer = footer };
        var (pdf, _) = await CompositionKit.WriteAsync(creator, new(CompositionKit.CreateStyles(creator), [section]), null);
        using var document = PdfDocumentReader.Open(pdf, null);
        await using var writer = new StringWriter();

        await PdfSemanticExport.WriteMarkdownAsync(document, writer, null, CancellationToken.None);
        var markdown = writer.ToString();

        await Assert.That(markdown).Contains("Second body.");
        await Assert.That(markdown).DoesNotContain("2026 report");
    }

    /// <summary>A cancelled token stops the export.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CancellationStopsExport()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true), null);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await using var writer = new StringWriter();

        await Assert.That(() => PdfSemanticExport.WriteMarkdownAsync(document, writer, null, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Text with Markdown markup is escaped so it reads as text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MarkdownEscapesMarkup()
    {
        var markdown = await ExportAsync(static (d, w) => PdfSemanticExport.WriteMarkdownAsync(d, w, null, CancellationToken.None));

        await Assert.That(markdown).Contains("Fish & chips \\<b\\>");
    }

    /// <summary>Links are written only for web, mail and relative addresses, so a script address stays plain text.</summary>
    /// <param name="uri">The address.</param>
    /// <param name="safe">Whether it is written as a link.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("https://example.com", true)]
    [Arguments("mailto:a@example.com", true)]
    [Arguments("notes/page.html", true)]
    [Arguments("javascript:alert(1)", false)]
    [Arguments(" JavaScript:alert(1)", false)]
    [Arguments("data:text/html,x", false)]
    [Arguments("//evil.example/x", false)]
    public async Task OnlySafeLinksAreWritten(string uri, bool safe) => await Assert.That(SemanticInline.IsSafe(uri)).IsEqualTo(safe);

    /// <summary>Exports the test document.</summary>
    /// <param name="export">The export.</param>
    /// <returns>The text written.</returns>
    private static async Task<string> ExportAsync(Func<PdfDocument, TextWriter, Task> export)
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true), null);
        await using var writer = new StringWriter();
        await export(document, writer);
        return writer.ToString();
    }

    /// <summary>Composes a tagged report with a heading, a link, a list, a table with a merged cell and a running header.</summary>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <returns>The file.</returns>
    private static async Task<byte[]> CreateAsync(bool tagged)
    {
        var creator = CompositionKit.CreateCreator(tagged);
        PdfBlock[] blocks =
        [
            new PdfParagraph([new PdfRun("Quarterly report")]) { Style = PdfStyleNames.GetHeading(1) },
            new PdfParagraph([new PdfRun("See "), PdfHyperlink.To(PdfLinkTarget.ToUri(Site), "the site"), new PdfRun(".")]),
            PdfParagraph.Of("Fish & chips <b>"),
            PdfList.Bulleted("First point", "Second point"),
            new PdfGrid(
                [PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)],
                [new([new([PdfParagraph.Of("Item")]), new([PdfParagraph.Of("Cost")])]), new([new([PdfParagraph.Of("Tea")]), new([PdfParagraph.Of("3")])])]) { HeaderRows = 1 },
            new PdfGrid(
                [PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)],
                [
                    new([new([PdfParagraph.Of("Name")]), new([PdfParagraph.Of("Value")])]),
                    new([new([PdfParagraph.Of("a")]), new([PdfParagraph.Of("1")])]),
                    new([new([PdfParagraph.Of("Both columns")]) { ColumnSpan = BothColumns }]),
                ]) { HeaderRows = 1 },
            PdfPageBreak.Instance,
            PdfParagraph.Of("Closing page."),
        ];
        var section = new PdfSection(blocks) { Setup = CompositionKit.CreateSetup(PageHeight), Header = PdfRunningContent.Of(PdfParagraph.Of(HeaderText)) };
        var composition = new PdfComposition(CompositionKit.CreateStyles(creator), [section]) { Title = "Test" };
        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        return pdf;
    }
}
