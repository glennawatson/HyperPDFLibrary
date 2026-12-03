// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Export;

/// <summary>Checks the export of quotes, code, captions, figures, numbered lists and page furniture from a hand-tagged page.</summary>
public sealed partial class PdfSemanticExportTests
{
    /// <summary>The side of the hand-tagged page.</summary>
    private const float TaggedSide = 600F;

    /// <summary>The text size on the hand-tagged page.</summary>
    private const float TaggedTextSize = 10F;

    /// <summary>The distance between lines on the hand-tagged page.</summary>
    private const float TaggedLeading = 16F;

    /// <summary>The left edge of the hand-tagged page's text.</summary>
    private const float TaggedLeft = 40F;

    /// <summary>The top line of the hand-tagged page.</summary>
    private const float TaggedTop = 560F;

    /// <summary>The second column of the hand-tagged table.</summary>
    private const float TaggedSecondColumn = 200F;

    /// <summary>The text of the hand-tagged page's header.</summary>
    private const string TaggedHeader = "Page furniture line";

    /// <summary>The caption structure type.</summary>
    private const string CaptionTag = "Caption";

    /// <summary>The figure's alternative text.</summary>
    private const string FigureAlternative = "Chart of sales";

    /// <summary>Quotes, code, captions and figures become their Markdown forms, with furniture on request.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MarkdownWritesQuotesCodeCaptionsAndFigures()
    {
        var markdown = await ExportTaggedAsync(static (d, w) => PdfSemanticExport.WriteMarkdownAsync(d, w, new() { IncludeArtifacts = true }, CancellationToken.None));

        await Assert.That(markdown).Contains("> Quoted line");
        await Assert.That(markdown).Contains("> Bare quote");
        await Assert.That(markdown).Contains("```\nrun ``x`` now\n```");
        await Assert.That(markdown).Contains("*Loose caption*");
        await Assert.That(markdown).Contains($"*[Figure: {FigureAlternative}]*");
        await Assert.That(markdown).Contains("*Figure caption*");
        await Assert.That(markdown).Contains("*[Figure]*");
        await Assert.That(markdown).Contains("*Table caption*");
        await Assert.That(markdown).Contains("1. One");
        await Assert.That(markdown).Contains("Replaced");
        await Assert.That(markdown).Contains($"{TaggedHeader} Page 7");
    }

    /// <summary>Quotes, code, captions, figures and row headers become their HTML elements, with furniture on request.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HtmlWritesQuotesCodeCaptionsAndFigures()
    {
        var html = await ExportTaggedAsync(static (d, w) => PdfSemanticExport.WriteHtmlAsync(d, w, new() { IncludeArtifacts = true }, CancellationToken.None));

        await Assert.That(html).Contains("<blockquote>");
        await Assert.That(html).Contains("<pre><code>run ``x`` now</code></pre>");
        await Assert.That(html).Contains($"<figure role=\"img\" aria-label=\"{FigureAlternative}\">");
        await Assert.That(html).Contains("<figcaption>Figure caption</figcaption>");
        await Assert.That(html).Contains("<caption>Table caption</caption>");
        await Assert.That(html).Contains("scope=\"row\"");
        await Assert.That(html).Contains("<ol>");
        await Assert.That(html).Contains(TaggedHeader);
    }

    /// <summary>JSON lists the furniture, list numbering and pagination when asked for them.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task JsonWritesFurnitureAndNumbering()
    {
        using var document = PdfDocumentReader.Open(CreateTagged(), null);
        await using var stream = new MemoryStream();

        await PdfSemanticExport.WriteJsonAsync(document, stream, new() { IncludeArtifacts = true }, CancellationToken.None);
        var text = Encoding.UTF8.GetString(stream.ToArray());

        await Assert.That(text).Contains("\"artifacts\":[");
        await Assert.That(text).Contains(TaggedHeader);
        await Assert.That(text).Contains("\"numbering\":\"decimal\"");
    }

    /// <summary>Exports the hand-tagged page.</summary>
    /// <param name="export">The export.</param>
    /// <returns>The text written.</returns>
    private static async Task<string> ExportTaggedAsync(Func<PdfDocument, TextWriter, Task> export)
    {
        using var document = PdfDocumentReader.Open(CreateTagged(), null);
        await using var writer = new StringWriter();
        await export(document, writer);
        return writer.ToString();
    }

    /// <summary>Writes a page tagged by hand with each kind of block the writers handle.</summary>
    /// <returns>The file.</returns>
    private static byte[] CreateTagged()
    {
        var creator = new PdfDocumentCreator(new() { Title = "Structures", Language = "en", Tagged = true });
        var tags = creator.Tags!;
        var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
        var root = tags.Root;
        var lines = new List<(PdfTagElement Element, float X, string Text)>
        {
            (tags.AddElement(root, "H1"), TaggedLeft, "Structures"),
            (tags.AddElement(tags.AddElement(root, "BlockQuote"), "P"), TaggedLeft, "Quoted line"),
            (tags.AddElement(root, "BlockQuote"), TaggedLeft, "Bare quote"),
            (tags.AddElement(root, "Code"), TaggedLeft, "run ``x`` now"),
            (tags.AddElement(root, CaptionTag), TaggedLeft, "Loose caption"),
        };
        var figure = tags.AddElement(root, "Figure", new() { AlternativeText = FigureAlternative });
        lines.Add((tags.AddElement(figure, CaptionTag), TaggedLeft, "Figure caption"));
        lines.Add((tags.AddElement(figure, "P"), TaggedLeft, "Figure note"));
        lines.Add((tags.AddElement(root, "Figure"), TaggedLeft, "Bare figure"));
        var table = tags.AddElement(root, "Table");
        lines.Add((tags.AddElement(table, CaptionTag), TaggedLeft, "Table caption"));
        var row = tags.AddElement(table, "TR");
        lines.Add((tags.AddElement(row, "TH", new() { TableScope = PdfTableScope.Row }), TaggedLeft, "Row head"));
        lines.Add((tags.AddElement(row, "TD"), TaggedSecondColumn, "Value"));
        var list = tags.AddElement(root, "L", new(PdfTagOptions.Default, PdfListNumbering.Decimal));
        lines.Add((tags.AddElement(tags.AddElement(list, "LI"), "LBody"), TaggedLeft, "One"));
        lines.Add((tags.AddElement(tags.AddElement(root, "P"), "Span", new() { ActualText = "Replaced" }), TaggedLeft, "xx"));

        using (var canvas = creator.BeginPage(TaggedSide, TaggedSide))
        {
            // The canvas is a ref struct, so it is drawn on here rather than handed to a helper by value.
            canvas.BeginArtifact(PdfArtifactKind.Pagination);
            canvas.DrawText(font, TaggedTextSize, TaggedLeft, TaggedSide - TaggedTextSize, TaggedHeader);
            canvas.DrawText(font, TaggedTextSize, TaggedSecondColumn, TaggedSide - TaggedTextSize, "Page 7");
            canvas.EndArtifact();
            var y = TaggedTop;
            foreach (var (element, x, text) in lines)
            {
                canvas.BeginContent(element);
                canvas.DrawText(font, TaggedTextSize, x, y, text);
                canvas.EndContent();
                y -= TaggedLeading;
            }

            _ = canvas.Finish();
        }

        return creator.ToArray();
    }
}
