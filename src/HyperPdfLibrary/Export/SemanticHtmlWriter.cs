// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>Writes a page's reading structure as semantic HTML, with every piece of text and every address escaped.</summary>
internal static class SemanticHtmlWriter
{
    /// <summary>The deepest HTML heading level.</summary>
    private const int DeepestHeading = 6;

    /// <summary>Writes a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the HTML.</param>
    internal static void WritePage(PdfSemanticPage page, SemanticContext options, StringBuilder output)
    {
        _ = output.Append("<section");
        if (options.IncludePageAnchors)
        {
            _ = output.Append(" id=\"page-").Append(page.PageIndex + 1).Append('"');
        }

        _ = output.Append(" data-origin=\"").Append(page.Origin.ToString().ToLowerInvariant()).Append("\">\n");
        foreach (var node in page.Nodes)
        {
            WriteBlock(node, options, output);
        }

        if (options.IncludeArtifacts)
        {
            WriteArtifacts(page, output);
        }

        _ = output.Append("</section>\n");
    }

    /// <summary>Writes a table, which Markdown also uses for tables a pipe table cannot hold.</summary>
    /// <param name="table">The table.</param>
    /// <param name="output">Receives the HTML.</param>
    internal static void WriteTable(SemanticTable table, StringBuilder output)
    {
        _ = output.Append("<table>\n");
        foreach (var caption in table.Captions)
        {
            _ = output.Append("<caption>");
            WriteInline(caption, output);
            _ = output.Append("</caption>\n");
        }

        for (var r = 0; r < table.Rows.Count; r++)
        {
            _ = output.Append(r == 0 && table.HeaderRows > 0 ? "<thead>\n" : string.Empty).Append(r == table.HeaderRows ? "<tbody>\n" : string.Empty).Append("<tr>");
            foreach (var cell in table.Rows[r])
            {
                WriteCell(cell, output);
            }

            _ = output.Append("</tr>\n").Append(r == table.HeaderRows - 1 ? "</thead>\n" : string.Empty);
        }

        _ = output.Append(table.Rows.Count > table.HeaderRows ? "</tbody>\n" : string.Empty).Append("</table>\n");
    }

    /// <summary>Writes a node's inline content, with links only for safe addresses.</summary>
    /// <param name="node">The node.</param>
    /// <param name="output">Receives the HTML.</param>
    /// <param name="omitLabel">Whether the list element supplies this item's label.</param>
    internal static void WriteInline(PdfSemanticNode node, StringBuilder output, bool omitLabel = false)
    {
        foreach (var piece in SemanticInline.Read(node, omitLabel))
        {
            if (piece.Uri is { } uri && SemanticInline.IsSafe(uri))
            {
                _ = output.Append("<a href=\"").Append(WebUtility.HtmlEncode(uri)).Append("\">").Append(WebUtility.HtmlEncode(piece.Text)).Append("</a>");
                continue;
            }

            _ = output.Append(WebUtility.HtmlEncode(piece.Text));
        }
    }

    /// <summary>Writes a block node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteBlock(PdfSemanticNode node, SemanticContext options, StringBuilder output)
    {
        if (options.Skips(node))
        {
            return;
        }

        switch (node.Role)
        {
            case PdfSemanticRole.Heading:
            {
                var level = Math.Clamp(node.Level, 1, DeepestHeading);
                WriteElement($"h{level}", node, output);
                break;
            }

            case PdfSemanticRole.List or PdfSemanticRole.TableOfContents:
            {
                WriteList(node, options, output);
                break;
            }

            case PdfSemanticRole.Table:
            {
                WriteTable(new(node), output);
                break;
            }

            default:
            {
                WriteOther(node, options, output);
                break;
            }
        }
    }

    /// <summary>Writes a figure, quote, code block, caption, group or paragraph.</summary>
    /// <param name="node">The node.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteOther(PdfSemanticNode node, SemanticContext options, StringBuilder output)
    {
        switch (node.Role)
        {
            case PdfSemanticRole.Figure:
            {
                WriteFigure(node, output);
                break;
            }

            case PdfSemanticRole.Quote:
            {
                WriteContainer("blockquote", node, options, output);
                break;
            }

            case PdfSemanticRole.Code:
            {
                _ = output.Append("<pre><code>").Append(WebUtility.HtmlEncode(SemanticInline.PlainText(node))).Append("</code></pre>\n");
                break;
            }

            case PdfSemanticRole.Group or PdfSemanticRole.TableRowGroup or PdfSemanticRole.ListBody:
            {
                WriteChildren(node, options, output);
                break;
            }

            default:
            {
                WriteElement("p", node, output);
                break;
            }
        }
    }

    /// <summary>Writes a node's inline content in an element.</summary>
    /// <param name="tag">The element's name.</param>
    /// <param name="node">The node.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteElement(string tag, PdfSemanticNode node, StringBuilder output)
    {
        _ = output.Append('<').Append(tag);
        WriteLanguage(node, output);
        _ = output.Append('>');
        WriteInline(node, output);
        _ = output.Append("</").Append(tag).Append(">\n");
    }

    /// <summary>Writes a node's children as blocks in an element.</summary>
    /// <param name="tag">The element's name.</param>
    /// <param name="node">The node.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteContainer(string tag, PdfSemanticNode node, SemanticContext options, StringBuilder output)
    {
        _ = output.Append('<').Append(tag).Append(">\n");
        if (node.Children.Count == 0)
        {
            WriteElement("p", node, output);
        }

        WriteChildren(node, options, output);
        _ = output.Append("</").Append(tag).Append(">\n");
    }

    /// <summary>Writes a node's children as blocks.</summary>
    /// <param name="node">The node.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteChildren(PdfSemanticNode node, SemanticContext options, StringBuilder output)
    {
        foreach (var child in node.Children)
        {
            WriteBlock(child, options, output);
        }
    }

    /// <summary>Writes a list; numbered lists become <c>ol</c>, others <c>ul</c>.</summary>
    /// <param name="node">The list.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteList(PdfSemanticNode node, SemanticContext options, StringBuilder output)
    {
        var tag = SemanticMarkdownWriter.IsOrdered(node.ListNumbering) ? "ol" : "ul";
        _ = output.Append('<').Append(tag).Append(">\n");
        foreach (var item in node.Children)
        {
            if (item.Role == PdfSemanticRole.Caption)
            {
                continue;
            }

            _ = output.Append("<li>");
            WriteItem(item, options, output);
            _ = output.Append("</li>\n");
        }

        _ = output.Append("</").Append(tag).Append(">\n");
    }

    /// <summary>Writes a list item's body, without its label, which the list element numbers.</summary>
    /// <param name="item">The item.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteItem(PdfSemanticNode item, SemanticContext options, StringBuilder output)
    {
        var body = SemanticInline.GetItemBody(item, out var inlineOnly);
        if (inlineOnly)
        {
            WriteInline(item, output, true);
            return;
        }

        foreach (var child in body)
        {
            WriteBlock(child, options, output);
        }
    }

    /// <summary>Writes a table cell, with its span and scope.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteCell(PdfSemanticNode cell, StringBuilder output)
    {
        var tag = cell.Role == PdfSemanticRole.TableHeaderCell ? "th" : "td";
        _ = output.Append('<').Append(tag);
        _ = cell.RowSpan > 1 ? output.Append(" rowspan=\"").Append(cell.RowSpan).Append('"') : output;
        _ = cell.ColumnSpan > 1 ? output.Append(" colspan=\"").Append(cell.ColumnSpan).Append('"') : output;
        _ = cell.Scope switch
        {
            PdfTableScope.Row => output.Append(" scope=\"row\""),
            PdfTableScope.Column => output.Append(" scope=\"col\""),
            _ => output,
        };
        _ = output.Append('>');
        WriteInline(cell, output);
        _ = output.Append("</").Append(tag).Append('>');
    }

    /// <summary>Writes a figure: its description as the image's label, and its captions.</summary>
    /// <param name="figure">The figure.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteFigure(PdfSemanticNode figure, StringBuilder output)
    {
        _ = output.Append("<figure");
        if (figure.AlternateText is { } alternate)
        {
            _ = output.Append(" role=\"img\" aria-label=\"").Append(WebUtility.HtmlEncode(alternate)).Append('"');
        }

        _ = output.Append(">\n");
        foreach (var caption in figure.Children)
        {
            if (caption.Role != PdfSemanticRole.Caption)
            {
                continue;
            }

            _ = output.Append("<figcaption>");
            WriteInline(caption, output);
            _ = output.Append("</figcaption>\n");
        }

        _ = output.Append("</figure>\n");
    }

    /// <summary>Writes the page furniture in an <c>aside</c>.</summary>
    /// <param name="page">The page.</param>
    /// <param name="output">Receives the HTML.</param>
    private static void WriteArtifacts(PdfSemanticPage page, StringBuilder output)
    {
        var artifacts = SemanticArtifact.Read(page);
        if (artifacts.Count == 0)
        {
            return;
        }

        _ = output.Append("<aside class=\"artifacts\">\n");
        foreach (var artifact in artifacts)
        {
            _ = output.Append("<p>").Append(WebUtility.HtmlEncode(artifact.Text)).Append("</p>\n");
        }

        _ = output.Append("</aside>\n");
    }

    /// <summary>Writes a node's language, when the tagged structure gives one.</summary>
    /// <param name="node">The node.</param>
    /// <param name="output">Receives the attribute.</param>
    private static void WriteLanguage(PdfSemanticNode node, StringBuilder output)
    {
        if (node.Language is { Length: > 0 } language)
        {
            _ = output.Append(" lang=\"").Append(WebUtility.HtmlEncode(language)).Append('"');
        }
    }
}
