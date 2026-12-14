// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>
/// Writes a page's reading structure as Markdown: headings, paragraphs, nested lists, pipe tables, quotes, code and links.
/// Tables a pipe table cannot hold, with merged cells or several header rows, are written as HTML.
/// </summary>
internal static class SemanticMarkdownWriter
{
    /// <summary>The deepest Markdown heading level.</summary>
    private const int DeepestHeading = 6;

    /// <summary>The fewest backticks of a code fence.</summary>
    private const int ShortestFence = 3;

    /// <summary>The characters that Markdown reads as markup anywhere in a line.</summary>
    private static readonly SearchValues<char> Markup = SearchValues.Create("\\`*_[]<>|");

    /// <summary>Writes a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the Markdown.</param>
    internal static void WritePage(PdfSemanticPage page, SemanticContext options, StringBuilder output)
    {
        if (options.IncludePageAnchors)
        {
            _ = output.Append("<a id=\"page-").Append(page.PageIndex + 1).Append("\"></a>\n\n");
        }

        foreach (var node in page.Nodes)
        {
            WriteBlock(node, options, output);
        }

        if (!options.IncludeArtifacts)
        {
            return;
        }

        foreach (var artifact in SemanticArtifact.Read(page))
        {
            _ = output.Append(Escape(artifact.Text)).Append("\n\n");
        }
    }

    /// <summary>Determines whether a list numbering is a numbered list.</summary>
    /// <param name="numbering">The numbering.</param>
    /// <returns><see langword="true"/> for numbers, letters and roman numerals.</returns>
    internal static bool IsOrdered(PdfListNumbering numbering) => numbering is PdfListNumbering.Decimal or PdfListNumbering.Ordered
        or PdfListNumbering.UpperRoman or PdfListNumbering.LowerRoman or PdfListNumbering.UpperAlpha or PdfListNumbering.LowerAlpha;

    /// <summary>Escapes text so Markdown reads it as text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text, on one line.</returns>
    internal static string Escape(string text)
    {
        var line = text.ReplaceLineEndings(" ");
        if (line.AsSpan().IndexOfAny(Markup) < 0)
        {
            return line;
        }

        var escaped = new StringBuilder(line.Length + line.Length);
        foreach (var c in line)
        {
            _ = Markup.Contains(c) ? escaped.Append('\\').Append(c) : escaped.Append(c);
        }

        return escaped.ToString();
    }

    /// <summary>Writes a block node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the Markdown.</param>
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
                _ = output.Append('#', Math.Clamp(node.Level, 1, DeepestHeading)).Append(' ').Append(Inline(node)).Append("\n\n");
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
    /// <param name="output">Receives the Markdown.</param>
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
                WriteQuote(node, options, output);
                break;
            }

            case PdfSemanticRole.Code:
            {
                WriteCode(SemanticInline.PlainText(node), output);
                break;
            }

            case PdfSemanticRole.Caption:
            {
                _ = output.Append('*').Append(Inline(node)).Append("*\n\n");
                break;
            }

            case PdfSemanticRole.Group or PdfSemanticRole.TableRowGroup or PdfSemanticRole.ListBody:
            {
                WriteChildren(node, options, output);
                break;
            }

            default:
            {
                WriteParagraph(node, output);
                break;
            }
        }
    }

    /// <summary>Writes a node's children as blocks.</summary>
    /// <param name="node">The node.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteChildren(PdfSemanticNode node, SemanticContext options, StringBuilder output)
    {
        foreach (var child in node.Children)
        {
            WriteBlock(child, options, output);
        }
    }

    /// <summary>Writes a node's inline content as a paragraph, when it has any.</summary>
    /// <param name="node">The node.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteParagraph(PdfSemanticNode node, StringBuilder output)
    {
        var text = Inline(node);
        if (text.Trim().Length > 0)
        {
            _ = output.Append(text).Append("\n\n");
        }
    }

    /// <summary>Gets a node's inline content as Markdown, with links only for safe addresses.</summary>
    /// <param name="node">The node.</param>
    /// <param name="omitLabel">Whether Markdown's list marker supplies this item's label.</param>
    /// <returns>The Markdown.</returns>
    private static string Inline(PdfSemanticNode node, bool omitLabel = false)
    {
        var text = new StringBuilder();
        foreach (var piece in SemanticInline.Read(node, omitLabel))
        {
            var escaped = Escape(piece.Text);
            _ = piece.Uri is { } uri && SemanticInline.IsSafe(uri)
                ? text.Append('[').Append(escaped).Append("](<").Append(uri.Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal)).Append(">)")
                : text.Append(escaped);
        }

        return text.ToString().Trim();
    }

    /// <summary>Writes a list, with nested lists indented under their items.</summary>
    /// <param name="node">The list.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteList(PdfSemanticNode node, SemanticContext options, StringBuilder output)
    {
        var ordered = IsOrdered(node.ListNumbering);
        var number = 1;
        foreach (var item in node.Children)
        {
            if (item.Role == PdfSemanticRole.Caption)
            {
                continue;
            }

            var marker = ordered ? $"{number}. " : "- ";
            number++;
            var body = new StringBuilder();
            WriteItem(item, options, body);
            Indent(body.ToString().TrimEnd(), marker, new(' ', marker.Length), output);
        }

        _ = output.Append('\n');
    }

    /// <summary>Writes a list item's body, without its label, which the list marker replaces.</summary>
    /// <param name="item">The item.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteItem(PdfSemanticNode item, SemanticContext options, StringBuilder output)
    {
        var body = SemanticInline.GetItemBody(item, out var inlineOnly);
        if (inlineOnly)
        {
            _ = output.Append(Inline(item, true));
            return;
        }

        foreach (var child in body)
        {
            WriteBlock(child, options, output);
        }
    }

    /// <summary>Writes text with a prefix on its first line and another on the lines after.</summary>
    /// <param name="text">The text.</param>
    /// <param name="first">The first line's prefix.</param>
    /// <param name="rest">The other lines' prefix.</param>
    /// <param name="output">Receives the lines.</param>
    private static void Indent(string text, string first, string rest, StringBuilder output)
    {
        var lineNumber = 0;
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            var prefix = lineNumber == 0 ? first : rest;
            _ = line.IsEmpty ? output.Append(prefix.TrimEnd()) : output.Append(prefix).Append(line);
            _ = output.Append('\n');
            lineNumber++;
        }
    }

    /// <summary>Writes a block quote.</summary>
    /// <param name="node">The quote.</param>
    /// <param name="options">The options.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteQuote(PdfSemanticNode node, SemanticContext options, StringBuilder output)
    {
        var body = new StringBuilder();
        if (node.Children.Count == 0)
        {
            WriteParagraph(node, body);
        }

        WriteChildren(node, options, body);
        Indent(body.ToString().TrimEnd(), "> ", "> ", output);
        _ = output.Append('\n');
    }

    /// <summary>Writes a code block, fenced by more backticks than the code holds in a row.</summary>
    /// <param name="code">The code.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteCode(string code, StringBuilder output)
    {
        var longest = 0;
        var run = 0;
        foreach (var c in code)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        var fence = new string('`', Math.Max(longest + 1, ShortestFence));
        _ = output.Append(fence).Append('\n').Append(code.TrimEnd()).Append('\n').Append(fence).Append("\n\n");
    }

    /// <summary>Writes a figure as its description and captions; a figure without a description is not given one.</summary>
    /// <param name="figure">The figure.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteFigure(PdfSemanticNode figure, StringBuilder output)
    {
        _ = figure.AlternateText is { Length: > 0 } alternate
            ? output.Append("*[Figure: ").Append(Escape(alternate)).Append("]*\n\n")
            : output.Append("*[Figure]*\n\n");
        foreach (var caption in figure.Children)
        {
            if (caption.Role != PdfSemanticRole.Caption)
            {
                continue;
            }

            _ = output.Append('*').Append(Inline(caption)).Append("*\n\n");
        }
    }

    /// <summary>Writes a table as a pipe table, or as HTML when a pipe table cannot hold it.</summary>
    /// <param name="table">The table.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteTable(SemanticTable table, StringBuilder output)
    {
        if (!table.IsSimple)
        {
            SemanticHtmlWriter.WriteTable(table, output);
            _ = output.Append('\n');
            return;
        }

        foreach (var caption in table.Captions)
        {
            _ = output.Append('*').Append(Inline(caption)).Append("*\n\n");
        }

        WriteRow(table.Rows[0], output);
        _ = output.Append('|');
        foreach (var cell in table.Rows[0])
        {
            _ = output.Append(cell.Alignment switch
            {
                PdfTextAlignment.Center => " :-: |",
                PdfTextAlignment.End => " --: |",
                _ => " --- |",
            });
        }

        _ = output.Append('\n');
        for (var r = 1; r < table.Rows.Count; r++)
        {
            WriteRow(table.Rows[r], output);
        }

        _ = output.Append('\n');
    }

    /// <summary>Writes a pipe table row.</summary>
    /// <param name="row">The row's cells.</param>
    /// <param name="output">Receives the Markdown.</param>
    private static void WriteRow(List<PdfSemanticNode> row, StringBuilder output)
    {
        _ = output.Append('|');
        foreach (var cell in row)
        {
            _ = output.Append(' ').Append(Inline(cell)).Append(" |");
        }

        _ = output.Append('\n');
    }
}
