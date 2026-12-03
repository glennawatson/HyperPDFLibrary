// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Export;

/// <summary>Checks the writers on reading structures built node by node, for shapes a drawn page rarely gives.</summary>
public sealed partial class PdfSemanticExportTests
{
    /// <summary>The text of the node that is page furniture.</summary>
    private const string FurnitureText = "Running title";

    /// <summary>The text of the artifact node.</summary>
    private const string ArtifactText = "Skipped artifact";

    /// <summary>The figure's described text in the built page.</summary>
    private const string BuiltFigureText = "A small chart";

    /// <summary>A cell's text in the built tables.</summary>
    private const string CellText = "Cell";

    /// <summary>The word drawn between the parent's own words.</summary>
    private const string MiddleWord = "middle";

    /// <summary>The length of the middle word.</summary>
    private const int MiddleLength = 6;

    /// <summary>The span of the built table's merged cell.</summary>
    private const int TwoRows = 2;

    /// <summary>HTML leaves out furniture, writes a quote with no children as a paragraph, and gives cells their spans and scopes.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HtmlWritesBuiltNodes()
    {
        var html = PdfSemanticExport.ToHtml(BuiltPage(), null);

        await Assert.That(html).DoesNotContain(FurnitureText);
        await Assert.That(html).DoesNotContain(ArtifactText);
        await Assert.That(html).Contains("<blockquote>\n<p>Lone quote</p>");
        await Assert.That(html).Contains("<li>Inline item</li>");
        await Assert.That(html).Contains("rowspan=\"2\"");
        await Assert.That(html).Contains("scope=\"row\"");
        await Assert.That(html).Contains(BuiltFigureText);
        await Assert.That(html).Contains("<thead>\n<tr><th>Upper</th></tr>\n<tr><th>Lower</th></tr>\n</thead>\n</table>");
        await Assert.That(html).Contains("<li><a href=\"https://example.com/\">Linked item</a></li>");
        await Assert.That(html).Contains("<p>Grouped</p>");
        await Assert.That(html).Contains("<caption>Empty table</caption>");
        await Assert.That(PdfSemanticExport.ToHtml(BuiltPage(), new() { IncludeArtifacts = true })).Contains("Page 3");
        await Assert.That(PdfSemanticExport.ToHtml(BuiltPage() with { Artifacts = [] }, new() { IncludeArtifacts = true })).DoesNotContain("<aside");
        await Assert.That(static () => PdfSemanticExport.ToHtml(null!, null)).Throws<ArgumentNullException>();
    }

    /// <summary>Markdown writes a quote of several paragraphs, inline list items and aligned columns.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MarkdownWritesBuiltNodes()
    {
        var output = new StringBuilder();

        SemanticMarkdownWriter.WritePage(BuiltPage(), SemanticContext.Of(null), output);
        var markdown = output.ToString();

        await Assert.That(markdown).Contains("> Lone quote");
        await Assert.That(markdown).Contains("> First part\n>\n> Second part");
        await Assert.That(markdown).Contains("- Inline item");
        await Assert.That(markdown).Contains("| :-: | --: |");
        await Assert.That(markdown).DoesNotContain(FurnitureText);
    }

    /// <summary>JSON gives furniture its pagination when furniture is asked for, and leaves out bounds a node does not have.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task JsonWritesBuiltNodes()
    {
        await using var stream = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(stream))
        {
            SemanticJsonWriter.WritePage(writer, BuiltPage(), SemanticContext.Of(new() { IncludeArtifacts = true }));
        }

        var json = Encoding.UTF8.GetString(stream.ToArray());

        await Assert.That(json).Contains("\"pagination\":\"header\"");
        await Assert.That(json).Contains(FurnitureText);
        await Assert.That(json).DoesNotContain(ArtifactText);
        await Assert.That(json).DoesNotContain("\"bounds\"");
    }

    /// <summary>Furniture and artifacts are not chunk blocks.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BlocksLeaveOutFurniture()
    {
        var blocks = SemanticBlocks.Read(BuiltPage(), SemanticContext.Of(null));

        await Assert.That(blocks.Exists(static b => b.Text is FurnitureText or ArtifactText)).IsFalse();
        await Assert.That(blocks.Count).IsGreaterThan(0);
    }

    /// <summary>A node's own glyphs and its children's text are read in the order the glyphs were drawn.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OwnTextAndChildrenFollowGlyphOrder()
    {
        var creator = new PdfDocumentCreator(new());
        var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
        using (var canvas = creator.BeginPage(TaggedSide, TaggedSide))
        {
            canvas.DrawText(font, TaggedTextSize, TaggedLeft, TaggedTop, "Before middle after");
            _ = canvas.Finish();
        }

        using var document = PdfDocumentReader.Open(creator.ToArray(), null);
        var content = PdfReadingStructure.Read(document, 0).Content!;
        var drawn = new StringBuilder();
        for (var i = 0; i < content.GlyphCount; i++)
        {
            _ = drawn.Append(content.GetText(i));
        }

        var middle = drawn.ToString().IndexOf(MiddleWord, StringComparison.Ordinal);
        var all = Enumerable.Range(0, content.GlyphCount).ToArray();
        var parent = Node(PdfSemanticRole.Paragraph, string.Empty);
        parent.SetGlyphs(content, [.. all.Where(i => i < middle || i >= middle + MiddleLength)]);
        var child = Node(PdfSemanticRole.Inline, string.Empty);
        child.SetGlyphs(content, [.. all.Skip(middle).Take(MiddleLength)]);
        var sourceless = Node(PdfSemanticRole.Inline, "Unread");
        sourceless.SetItems([content.GlyphCount + 1]);
        parent.Add(child);
        parent.Add(sourceless);

        var text = SemanticInline.PlainText(parent);

        await Assert.That(text.IndexOf("Before", StringComparison.Ordinal)).IsLessThan(text.IndexOf(MiddleWord, StringComparison.Ordinal));
        await Assert.That(text.IndexOf(MiddleWord, StringComparison.Ordinal)).IsLessThan(text.IndexOf("after", StringComparison.Ordinal));
    }

    /// <summary>Builds a page node by node.</summary>
    /// <returns>The page.</returns>
    private static PdfSemanticPage BuiltPage()
    {
        var quote = Node(PdfSemanticRole.Quote, "Lone quote");
        var parts = Node(PdfSemanticRole.Quote, string.Empty, Node(PdfSemanticRole.Paragraph, "First part"), Node(PdfSemanticRole.Paragraph, "Second part"));
        var list = Node(PdfSemanticRole.List, string.Empty, Node(PdfSemanticRole.ListItem, string.Empty, Node(PdfSemanticRole.Inline, "Inline item")));
        var header = Node(PdfSemanticRole.Paragraph, FurnitureText);
        header.Pagination = PdfPaginationKind.Header;
        var centre = Node(PdfSemanticRole.TableHeaderCell, "A");
        centre.Alignment = Structure.Tagged.PdfTextAlignment.Center;
        var end = Node(PdfSemanticRole.TableHeaderCell, "B");
        end.Alignment = Structure.Tagged.PdfTextAlignment.End;
        var aligned = Node(
            PdfSemanticRole.Table,
            string.Empty,
            Node(PdfSemanticRole.TableRow, string.Empty, centre, end),
            Node(PdfSemanticRole.TableRow, string.Empty, Node(PdfSemanticRole.TableCell, CellText), Node(PdfSemanticRole.TableCell, CellText)));
        var tall = Node(PdfSemanticRole.TableHeaderCell, "Tall");
        tall.RowSpan = TwoRows;
        tall.Scope = PdfTableScope.Row;
        var spanned = Node(
            PdfSemanticRole.Table,
            string.Empty,
            Node(
                PdfSemanticRole.TableRowGroup,
                string.Empty,
                Node(PdfSemanticRole.TableRow, string.Empty, tall, Node(PdfSemanticRole.TableCell, CellText)),
                Node(PdfSemanticRole.TableRow, string.Empty, Node(PdfSemanticRole.TableCell, CellText))));
        var headed = Node(
            PdfSemanticRole.Table,
            string.Empty,
            Node(PdfSemanticRole.TableRow, string.Empty, Node(PdfSemanticRole.TableHeaderCell, "Upper")),
            Node(PdfSemanticRole.TableRow, string.Empty, Node(PdfSemanticRole.TableHeaderCell, "Lower")));
        var link = Node(PdfSemanticRole.Link, "Linked item");
        link.LinkUri = "https://example.com/";
        var links = Node(PdfSemanticRole.List, string.Empty, Node(PdfSemanticRole.ListItem, string.Empty, link));
        var groups = new[]
        {
            Node(PdfSemanticRole.Group, string.Empty, Node(PdfSemanticRole.Paragraph, "Grouped")),
            Node(PdfSemanticRole.ListBody, string.Empty, Node(PdfSemanticRole.Paragraph, "Body")),
            Node(PdfSemanticRole.TableRowGroup, string.Empty, Node(PdfSemanticRole.Paragraph, "Rows")),
            Node(PdfSemanticRole.Table, string.Empty, Node(PdfSemanticRole.Caption, "Empty table")),
        };
        var figure = Node(PdfSemanticRole.Figure, string.Empty);
        figure.InferredAlternateText = BuiltFigureText;
        var withFigure = Node(PdfSemanticRole.Paragraph, string.Empty, figure);
        PdfSemanticNode[] nodes = [Node(PdfSemanticRole.Artifact, ArtifactText), header, quote, parts, list, aligned, spanned, withFigure, headed, links, .. groups];
        return new(0, PdfNodeOrigin.Tagged, nodes, null) { Artifacts = [Node(PdfSemanticRole.Artifact, "Page 3")] };
    }

    /// <summary>Makes a node.</summary>
    /// <param name="role">The role.</param>
    /// <param name="text">The text.</param>
    /// <param name="children">The children.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Node(PdfSemanticRole role, string text, params PdfSemanticNode[] children)
    {
        var node = new PdfSemanticNode(role, PdfNodeOrigin.Tagged, 0) { Text = text };
        foreach (var child in children)
        {
            node.Add(child);
        }

        return node;
    }
}
