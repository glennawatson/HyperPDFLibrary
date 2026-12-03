// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks the Markdown converter's mapping onto composition blocks, its refusals, and its notes.</summary>
public sealed partial class PdfMarkdownTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The level of a second-level heading.</summary>
    private const int SecondLevel = 2;

    /// <summary>The number an ordered list in the tests starts at.</summary>
    private const int ListStart = 3;

    /// <summary>The nesting limit of the nesting test.</summary>
    private const int ShallowNesting = 2;

    /// <summary>The number of columns of the table test.</summary>
    private const int TableColumns = 3;

    /// <summary>The number of rows of the table test, with its header.</summary>
    private const int TableRows = 3;

    /// <summary>Headings take the heading styles and a bookmark named the way GitHub names anchors, made unique when repeated.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadingsHaveStylesAndBookmarks()
    {
        var blocks = Convert("# Getting Started!\n\nSecond\n------\n\n# Getting Started");

        var first = (PdfParagraph)blocks[0];
        await Assert.That(first.Style).IsEqualTo(PdfStyleNames.GetHeading(1));
        await Assert.That(((PdfBookmark)first.Inlines[0]).Name).IsEqualTo("getting-started");
        await Assert.That(((PdfParagraph)blocks[1]).Style).IsEqualTo(PdfStyleNames.GetHeading(SecondLevel));
        await Assert.That(((PdfBookmark)((PdfParagraph)blocks[2]).Inlines[0]).Name).IsEqualTo("getting-started-1");
    }

    /// <summary>Emphasis, strong, strikethrough and code spans become runs with those formats, and markup inside code stays text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InlineFormatsAreMapped()
    {
        var runs = Runs(Convert("a *b* **c** ~~d~~ `*e*` snake_case_name")[0]);

        await Assert.That(runs.Single(static r => r.Text == "b").Format!.Italic).IsTrue();
        await Assert.That(runs.Single(static r => r.Text == "c").Format!.Bold).IsTrue();
        await Assert.That(runs.Single(static r => r.Text == "d").Format!.Strikeout).IsTrue();
        await Assert.That(runs.Exists(static r => r.Text == "*e*")).IsTrue();
        await Assert.That(string.Concat(runs.Select(static r => r.Text))).EndsWith("snake_case_name");
    }

    /// <summary>Links to <c>#</c> anchors go to bookmarks, other links to URIs, reference links resolve, and script links lose their link.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LinksAreMappedAndScriptLinksRefused()
    {
        var result = PdfMarkdown.Convert("[intro](#intro) [site][s] [bad](javascript:alert(1))\n\n[s]: https://example.com \"Site\"", null, CancellationToken.None);
        var content = ((PdfParagraph)result.Blocks[0]).Inlines;
        var links = content.OfType<PdfHyperlink>().ToList();

        await Assert.That(links.Count).IsEqualTo(SecondLevel);
        await Assert.That(links[0].Target.Kind).IsEqualTo(PdfLinkKind.Bookmark);
        await Assert.That(links[1].Target.Value).IsEqualTo("https://example.com");
        await Assert.That(links[1].Description).IsEqualTo("Site");
        await Assert.That(result.Diagnostics.Single().Issue).IsEqualTo(PdfMarkdownIssue.UnsafeLink);
        await Assert.That(content.OfType<PdfRun>().Any(static r => r.Text == "bad")).IsTrue();
    }

    /// <summary>Images come from the resolver; remote ones are refused unless allowed, and missing ones show their alternative text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ImagesComeOnlyFromTheResolver()
    {
        var requests = new List<PdfMarkdownImageRequest>();
        var options = new PdfMarkdownOptions { ResolveImage = r => Resolve(r, requests) };

        var result = PdfMarkdown.Convert("![A chart](chart.png) ![Gone](gone.png) ![Remote](https://example.com/a.png)", options, CancellationToken.None);
        var texts = Runs(result.Blocks[0]).ConvertAll(static r => r.Text);

        await Assert.That(requests.Count).IsEqualTo(SecondLevel);
        await Assert.That(requests[0].AlternativeText).IsEqualTo("A chart");
        await Assert.That(texts).Contains("IMAGE");
        await Assert.That(texts).Contains("[Gone]");
        await Assert.That(texts).Contains("[Remote]");
        await Assert.That(result.Diagnostics.Select(static d => d.Issue)).Contains(PdfMarkdownIssue.MissingAsset);
        await Assert.That(result.Diagnostics.Select(static d => d.Issue)).Contains(PdfMarkdownIssue.RemoteAsset);
    }

    /// <summary>Footnote references become footnotes holding their definitions, and undefined ones are noted.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FootnotesAreMapped()
    {
        var result = PdfMarkdown.Convert("Text[^a] and[^missing].\n\n[^a]: The note.\n    More of it.", null, CancellationToken.None);
        var paragraph = (PdfParagraph)result.Blocks[0];
        var note = paragraph.Inlines.OfType<PdfFootnote>().Single();

        await Assert.That(result.Blocks.Count).IsEqualTo(1);
        await Assert.That(Runs(note.Content[0])[0].Text).IsEqualTo("The note. More of it.");
        await Assert.That(result.Diagnostics.Single().Issue).IsEqualTo(PdfMarkdownIssue.MissingFootnote);
    }

    /// <summary>Lists nest, numbered lists keep their start, and quotes take the quote style.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ListsAndQuotesAreMapped()
    {
        var blocks = Convert("3. one\n4. two\n   - inner\n   - more\n\n> quoted\n> text");

        var list = (PdfList)blocks[0];
        await Assert.That(list.Kind).IsEqualTo(PdfListKind.Numbered);
        await Assert.That(list.Start).IsEqualTo(ListStart);
        await Assert.That(list.Items.Count).IsEqualTo(SecondLevel);
        var inner = (PdfList)list.Items[1].Blocks[1];
        await Assert.That(inner.Kind).IsEqualTo(PdfListKind.Bullet);
        await Assert.That(inner.Items.Count).IsEqualTo(SecondLevel);
        var quote = (PdfParagraph)blocks[1];
        await Assert.That(quote.Style).IsEqualTo(PdfStyleNames.Quote);
        await Assert.That(Runs(quote)[0].Text).IsEqualTo("quoted text");
    }

    /// <summary>Fenced code keeps its lines and indent, and markup inside it stays text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CodeBlocksKeepTheirLines()
    {
        var blocks = Convert("```csharp\nif (x)\n  *y*;\n```\n\n---");

        var code = (PdfParagraph)blocks[0];
        await Assert.That(code.Inlines.OfType<PdfLineBreak>().Count()).IsEqualTo(1);
        await Assert.That(Runs(code)[1].Text).IsEqualTo("\u00A0\u00A0*y*;");
        await Assert.That(code.Format!.Shading).IsNotNull();
        await Assert.That(blocks[1]).IsTypeOf<PdfRule>();
    }

    /// <summary>Pipe tables become grids with a header row and the column alignments the delimiter row asks for.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TablesBecomeGrids()
    {
        var blocks = Convert("| a | b | c |\n|:--|:-:|--:|\n| 1 | 2 | 3 |\n| x \\| y | | z |");

        var grid = (PdfGrid)blocks[0];
        await Assert.That(grid.Columns.Count).IsEqualTo(TableColumns);
        await Assert.That(grid.Rows.Count).IsEqualTo(TableRows);
        await Assert.That(grid.HeaderRows).IsEqualTo(1);
        await Assert.That(((PdfParagraph)grid.Rows[1].Cells[1].Blocks[0]).Format!.Alignment).IsEqualTo(HyperPdfLibrary.Creation.PdfTextAlignment.Center);
        await Assert.That(Runs(grid.Rows[TableRows - 1].Cells[0].Blocks[0])[0].Text).IsEqualTo("x | y");
    }

    /// <summary>Raw HTML is never interpreted: it is shown as text by default, dropped on request, and noted either way.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RawHtmlIsNeverInterpreted()
    {
        const string Html = "<div onclick=\"x()\">\nhi\n</div>";

        var shown = PdfMarkdown.Convert(Html, null, CancellationToken.None);
        var dropped = PdfMarkdown.Convert(Html, new() { OmitRawHtml = true }, CancellationToken.None);

        await Assert.That(Runs(shown.Blocks[0])[0].Text).IsEqualTo("<div onclick=\"x()\">");
        await Assert.That(shown.Diagnostics.Single().Issue).IsEqualTo(PdfMarkdownIssue.RawHtml);
        await Assert.That(dropped.Blocks.Count).IsEqualTo(0);
        await Assert.That(dropped.Diagnostics.Single().Issue).IsEqualTo(PdfMarkdownIssue.RawHtml);
    }

    /// <summary>Nesting deeper than the limit is shown as plain paragraphs, with a note.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DeepNestingIsFlattened()
    {
        var result = PdfMarkdown.Convert("> > > > deep", new() { MaximumNesting = ShallowNesting }, CancellationToken.None);

        await Assert.That(result.Diagnostics.Single().Issue).IsEqualTo(PdfMarkdownIssue.NestingTooDeep);
        await Assert.That(result.Blocks.Count).IsEqualTo(1);
    }

    /// <summary>A cancelled token stops the conversion.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CancellationStopsConversion()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.That(() => PdfMarkdown.Convert("# a\n\nb", null, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Converted Markdown composes into a PDF with its text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ConvertedMarkdownComposes()
    {
        var blocks = Convert("# Title\n\nSome **bold** text.\n\n- one\n- two\n\n| h |\n|---|\n| cell |");
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, [.. blocks]);

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        var text = (await CompositionKit.PageTextsAsync(pdf, 1))[0];

        await Assert.That(text).Contains("Title");
        await Assert.That(text).Contains("bold");
        await Assert.That(text).Contains("two");
        await Assert.That(text).Contains("cell");
    }

    /// <summary>Supplies the image named <c>chart.png</c> as a stand-in run, and records every request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="requests">Receives the request.</param>
    /// <returns>The stand-in, or <see langword="null"/> for other images.</returns>
    private static PdfRun? Resolve(PdfMarkdownImageRequest request, List<PdfMarkdownImageRequest> requests)
    {
        requests.Add(request);
        return request.Source == "chart.png" ? new PdfRun("IMAGE") : null;
    }

    /// <summary>Converts Markdown with the default options.</summary>
    /// <param name="markdown">The Markdown.</param>
    /// <returns>The blocks.</returns>
    private static IReadOnlyList<PdfBlock> Convert(string markdown) => PdfMarkdown.Convert(markdown, null, CancellationToken.None).Blocks;

    /// <summary>Gets the runs of a paragraph, outside links and notes.</summary>
    /// <param name="block">The paragraph.</param>
    /// <returns>The runs.</returns>
    private static List<PdfRun> Runs(PdfBlock block) => [.. ((PdfParagraph)block).Inlines.OfType<PdfRun>()];
}
