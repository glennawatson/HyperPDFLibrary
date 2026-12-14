// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how reading-order nodes are represented in Markdown and HTML.</summary>
public sealed class SemanticMarkdownWriterFuzzTests
{
    /// <summary>Both formats generate their own list marker instead of including the PDF label a second time.</summary>
    [Test]
    public void ListBodyDoesNotRepeatTheMarker() =>
        Gen.Select(Gen.Enum<PdfListNumbering>(), Gen.Bool, Gen.Char['a', 'z']).Sample(static (numbering, inline, letter) =>
        {
            var list = Node(PdfSemanticRole.List);
            list.ListNumbering = numbering;
            list.Add(Node(PdfSemanticRole.Caption, "list caption"));
            var item = Node(PdfSemanticRole.ListItem);
            item.Add(Node(PdfSemanticRole.ListLabel, "old marker"));
            item.Add(Node(inline ? PdfSemanticRole.Inline : PdfSemanticRole.Paragraph, letter.ToString()));
            list.Add(item);
            var page = new PdfSemanticPage(0, PdfNodeOrigin.Tagged, [list], null);
            var options = SemanticContext.Of(new() { IncludePageAnchors = false });
            var html = new StringBuilder();
            var markdown = new StringBuilder();
            SemanticHtmlWriter.WritePage(page, options, html);
            SemanticMarkdownWriter.WritePage(page, options, markdown);
            var ordered = numbering is not (PdfListNumbering.None or PdfListNumbering.Description or PdfListNumbering.Unordered
                or PdfListNumbering.Disc or PdfListNumbering.Circle or PdfListNumbering.Square);
            var tag = ordered ? "ol" : "ul";
            var content = inline ? letter.ToString() : $"<p>{letter}</p>\n";
            return html.ToString().Contains($"<{tag}>\n<li>{content}</li>\n</{tag}>", StringComparison.Ordinal)
                && markdown.ToString().TrimEnd() == $"{(ordered ? "1. " : "- ")}{letter}";
        });

    /// <summary>Code fences are longer than the longest internal backtick run. Quote prefixes survive nested paragraphs.</summary>
    [Test]
    public void QuotesAndCodePreserveTheirBoundaries() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Char['A', 'Z']).Sample(static (length, nested, letter) =>
        {
            const int minimumFence = 3;
            var ticks = new string('`', length);
            var fence = new string('`', Math.Max(length + 1, minimumFence));
            var code = $"{letter}{ticks}x";
            var quote = Node(PdfSemanticRole.Quote, letter.ToString());
            if (nested)
            {
                quote.Add(Node(PdfSemanticRole.Paragraph, letter.ToString()));
                quote.Add(Node(PdfSemanticRole.Paragraph, "next"));
            }

            var page = new PdfSemanticPage(0, PdfNodeOrigin.Tagged, [quote, Node(PdfSemanticRole.Code, code)], null);
            var options = SemanticContext.Of(new() { IncludePageAnchors = false });
            var html = new StringBuilder();
            var markdown = new StringBuilder();
            SemanticHtmlWriter.WritePage(page, options, html);
            SemanticMarkdownWriter.WritePage(page, options, markdown);
            var quoted = nested ? $"> {letter}\n>\n> next" : $"> {letter}";
            return markdown.ToString() == $"{quoted}\n\n{fence}\n{code}\n{fence}\n\n"
                && html.ToString().Contains($"<pre><code>{code}</code></pre>", StringComparison.Ordinal);
        });

    /// <summary>A figure is written with its captions, and its other children are left out.</summary>
    [Test]
    public void FiguresKeepOnlyTheirCaptions() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Char['a', 'z']))
            .Sample(static (described, captioned, letter) =>
            {
                var figure = Node(PdfSemanticRole.Figure);
                figure.InferredAlternateText = described ? "chart" : null;
                figure.Add(Node(PdfSemanticRole.Paragraph, "inside"));
                if (captioned)
                {
                    figure.Add(Node(PdfSemanticRole.Caption, letter.ToString()));
                }

                var page = new PdfSemanticPage(0, PdfNodeOrigin.Tagged, [figure], null);
                var options = SemanticContext.Of(new() { IncludePageAnchors = false });
                var html = new StringBuilder();
                var markdown = new StringBuilder();
                SemanticHtmlWriter.WritePage(page, options, html);
                SemanticMarkdownWriter.WritePage(page, options, markdown);
                return html.ToString().Contains($"<figcaption>{letter}</figcaption>", StringComparison.Ordinal) == captioned
                    && markdown.ToString().Contains($"*{letter}*", StringComparison.Ordinal) == captioned
                    && !html.ToString().Contains("inside", StringComparison.Ordinal);
            });

    /// <summary>Makes a tagged node with a simple text value.</summary>
    /// <param name="role">The type of node.</param>
    /// <param name="text">Its text.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Node(PdfSemanticRole role, string text = "") => new(role, PdfNodeOrigin.Tagged, 0) { Text = text };
}
