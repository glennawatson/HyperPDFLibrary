// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <content>Parses the block structure: headings, paragraphs, lists, quotes, code, tables, HTML and breaks.</content>
internal sealed partial class MarkdownParser
{
    /// <summary>Reads a setext underline: a line of only <c>=</c> or only <c>-</c>.</summary>
    /// <param name="text">The line.</param>
    /// <param name="level">The heading level it makes: 1 for <c>=</c> and 2 for <c>-</c>.</param>
    /// <returns><see langword="true"/> for an underline.</returns>
    private static bool TryReadUnderline(string text, out int level)
    {
        level = 0;
        var underline = text.AsSpan().Trim();
        if (underline.IsEmpty || Indent(text) >= CodeIndent || underline[0] is not ('=' or '-') || !underline.TrimStart(underline[0]).IsEmpty)
        {
            return false;
        }

        level = underline[0] == '=' ? 1 : SecondLevel;
        return true;
    }

    /// <summary>Collects the lines of a list item after its first: lines indented to its content, blank lines between them, and lazy paragraph lines.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The line after the item's first.</param>
    /// <param name="contentIndent">Where the item's content starts.</param>
    /// <param name="body">Receives the lines.</param>
    /// <returns>The line after the item.</returns>
    private static int CollectItem(List<MarkdownLine> lines, int i, int contentIndent, List<MarkdownLine> body)
    {
        while (i < lines.Count)
        {
            var text = lines[i].Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                var next = i + 1;
                if (next >= lines.Count || Indent(lines[next].Text) < contentIndent)
                {
                    break;
                }

                body.Add(lines[i] with { Text = string.Empty });
            }
            else if (Indent(text) >= contentIndent)
            {
                body.Add(lines[i] with { Text = Dedent(text, contentIndent) });
            }
            else if (!string.IsNullOrWhiteSpace(body[^1].Text) && !StartsBlock(text) && !TryReadListMarker(text, out _))
            {
                body.Add(lines[i] with { Text = text.TrimStart() });
            }
            else
            {
                break;
            }

            i++;
        }

        return i;
    }

    /// <summary>Adds lines as plain paragraphs, one for each run of non-blank lines.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="blocks">Receives the paragraphs.</param>
    private static void AddFlattened(List<MarkdownLine> lines, List<PdfBlock> blocks)
    {
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            if (!string.IsNullOrWhiteSpace(line.Text))
            {
                _ = text.Append(text.Length > 0 ? " " : string.Empty).Append(line.Text.Trim());
                continue;
            }

            FlushFlattened(text, blocks);
        }

        FlushFlattened(text, blocks);
    }

    /// <summary>Adds the gathered text of flattened lines as a paragraph, if there is any.</summary>
    /// <param name="text">The text; it is cleared.</param>
    /// <param name="blocks">Receives the paragraph.</param>
    private static void FlushFlattened(StringBuilder text, List<PdfBlock> blocks)
    {
        if (text.Length == 0)
        {
            return;
        }

        blocks.Add(PdfParagraph.Of(text.ToString()));
        _ = text.Clear();
    }

    /// <summary>Gets the alignment a delimiter cell's colons ask for.</summary>
    /// <param name="left">Whether it starts with a colon.</param>
    /// <param name="right">Whether it ends with a colon.</param>
    /// <returns>Centred for both, right for the right only, and left otherwise.</returns>
    private static PdfTextAlignment ToAlignment(bool left, bool right)
    {
        if (left && right)
        {
            return PdfTextAlignment.Center;
        }

        return right ? PdfTextAlignment.Right : PdfTextAlignment.Left;
    }

    /// <summary>Reads a table's delimiter row, such as <c>| :--- | ---: |</c>.</summary>
    /// <param name="text">The line.</param>
    /// <param name="maximumColumns">The most columns a table may have.</param>
    /// <param name="alignments">The alignment of each column.</param>
    /// <returns><see langword="true"/> for a delimiter row.</returns>
    private static bool TryReadAlignments(string text, int maximumColumns, out List<PdfTextAlignment> alignments)
    {
        alignments = [];
        if (!text.Contains('-', StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var cell in SplitRow(text))
        {
            var spec = cell.Trim();
            if (spec.Length == 0 || !spec.Trim(':').AsSpan().TrimStart('-').IsEmpty || !spec.Contains('-', StringComparison.Ordinal))
            {
                return false;
            }

            alignments.Add(ToAlignment(spec.StartsWith(':'), spec.EndsWith(':')));
        }

        // Every row of a table draws every column, so a delimiter row of countless columns is read as text.
        return alignments.Count <= maximumColumns;
    }

    /// <summary>Splits a table row into cells, at pipes that are not escaped.</summary>
    /// <param name="text">The row.</param>
    /// <returns>The cells' text.</returns>
    private static List<string> SplitRow(string text)
    {
        var row = text.Trim();
        row = row.StartsWith('|') ? row[1..] : row;
        row = row.EndsWith('|') && !row.EndsWith("\\|", StringComparison.Ordinal) ? row[..^1] : row;
        var cells = new List<string>();
        var cell = new StringBuilder();
        for (var i = 0; i < row.Length; i++)
        {
            if (row[i] == '\\' && i + 1 < row.Length && row[i + 1] == '|')
            {
                _ = cell.Append('|');
                i++;
            }
            else if (row[i] == '|')
            {
                cells.Add(cell.ToString());
                _ = cell.Clear();
            }
            else
            {
                _ = cell.Append(row[i]);
            }
        }

        cells.Add(cell.ToString());
        return cells;
    }

    /// <summary>Parses lines into blocks.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="depth">How deeply the lines are nested in lists and quotes.</param>
    /// <returns>The blocks.</returns>
    private List<PdfBlock> ParseBlocks(List<MarkdownLine> lines, int depth)
    {
        var blocks = new List<PdfBlock>();
        if (depth > _options.MaximumNesting)
        {
            ReportNesting(lines);
            AddFlattened(lines, blocks);
            return blocks;
        }

        var i = 0;
        while (i < lines.Count)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(lines[i].Text))
            {
                i++;
                continue;
            }

            i = ParseBlock(lines, i, depth, blocks);
        }

        return blocks;
    }

    /// <summary>Parses the block that starts at a line.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The line.</param>
    /// <param name="depth">How deeply the lines are nested.</param>
    /// <param name="blocks">Receives the block.</param>
    /// <returns>The line after the block.</returns>
    private int ParseBlock(List<MarkdownLine> lines, int i, int depth, List<PdfBlock> blocks)
    {
        var text = lines[i].Text;
        if (Indent(text) >= CodeIndent)
        {
            return ParseIndentedCode(lines, i, blocks);
        }

        var trimmed = text.TrimStart();
        if (TryReadFence(trimmed, out var fence))
        {
            return ParseFencedCode(lines, i, fence, Indent(text), blocks);
        }

        if (TryReadHeading(trimmed, out var level, out var content))
        {
            blocks.Add(MakeHeading(level, content, lines[i].Number));
            return i + 1;
        }

        if (IsThematicBreak(trimmed))
        {
            blocks.Add(new PdfRule());
            return i + 1;
        }

        return ParseContainer(lines, i, depth, blocks);
    }

    /// <summary>Parses a quote, list, HTML block, table or paragraph.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The first line.</param>
    /// <param name="depth">How deeply the lines are nested.</param>
    /// <param name="blocks">Receives the blocks.</param>
    /// <returns>The line after the block.</returns>
    private int ParseContainer(List<MarkdownLine> lines, int i, int depth, List<PdfBlock> blocks)
    {
        var trimmed = lines[i].Text.TrimStart();
        if (trimmed.StartsWith('>'))
        {
            return ParseQuote(lines, i, depth, blocks);
        }

        if (TryReadListMarker(lines[i].Text, out var marker))
        {
            return ParseList(lines, i, marker, depth, blocks);
        }

        if (IsHtmlBlockStart(trimmed))
        {
            return ParseHtml(lines, i, blocks);
        }

        return trimmed.Contains('|', StringComparison.Ordinal) && i + 1 < lines.Count && TryReadAlignments(lines[i + 1].Text, _options.MaximumTableColumns, out var alignments)
            ? ParseTable(lines, i, alignments, blocks)
            : ParseParagraph(lines, i, blocks);
    }

    /// <summary>Parses a paragraph, or a setext heading when an underline of <c>=</c> or <c>-</c> follows it.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The first line.</param>
    /// <param name="blocks">Receives the block.</param>
    /// <returns>The line after the paragraph.</returns>
    private int ParseParagraph(List<MarkdownLine> lines, int i, List<PdfBlock> blocks)
    {
        var start = i;
        var text = new StringBuilder(lines[i].Text.TrimStart());
        i++;
        while (i < lines.Count && !string.IsNullOrWhiteSpace(lines[i].Text))
        {
            // A line of hyphens also reads as a thematic break, so the underline is checked before the block starts.
            if (TryReadUnderline(lines[i].Text, out var level))
            {
                blocks.Add(MakeHeading(level, text.ToString(), lines[start].Number));
                return i + 1;
            }

            if (StartsBlock(lines[i].Text))
            {
                break;
            }

            _ = text.Append('\n').Append(lines[i].Text.TrimStart());
            i++;
        }

        blocks.Add(new PdfParagraph(ParseInlines(text.ToString(), lines[start].Number)));
        return i;
    }

    /// <summary>Makes a heading paragraph with a bookmark named the way GitHub names heading anchors.</summary>
    /// <param name="level">The level, from 1 to 6.</param>
    /// <param name="text">The heading's Markdown.</param>
    /// <param name="line">The line.</param>
    /// <returns>The heading.</returns>
    private PdfParagraph MakeHeading(int level, string text, int line)
    {
        var inlines = ParseInlines(text, line);
        var slug = Slug(PlainText(text));

        // A heading of punctuation alone has no name to link to.
        if (slug.Length > 0)
        {
            inlines.Insert(0, new PdfBookmark(MakeUnique(slug)));
        }

        return new(inlines) { Style = _options.HeadingStyle(level) };
    }

    /// <summary>Numbers a heading's name until no other heading has it.</summary>
    /// <param name="slug">The name the heading's text gives.</param>
    /// <returns>The name, with a number when it is taken.</returns>
    private string MakeUnique(string slug)
    {
        var name = slug;
        var count = _slugs.GetValueOrDefault(slug);
        while (_slugs.ContainsKey(name))
        {
            count++;
            name = $"{slug}-{count}";
        }

        _slugs[slug] = count;
        _slugs[name] = 0;
        return name;
    }

    /// <summary>Parses indented code.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The first line.</param>
    /// <param name="blocks">Receives the block.</param>
    /// <returns>The line after the code.</returns>
    private int ParseIndentedCode(List<MarkdownLine> lines, int i, List<PdfBlock> blocks)
    {
        var code = new List<string>();
        while (i < lines.Count && (Indent(lines[i].Text) >= CodeIndent || string.IsNullOrWhiteSpace(lines[i].Text)))
        {
            code.Add(Dedent(lines[i].Text, CodeIndent));
            i++;
        }

        while (code.Count > 0 && string.IsNullOrWhiteSpace(code[^1]))
        {
            code.RemoveAt(code.Count - 1);
        }

        blocks.Add(MakeCode(code));
        return i;
    }

    /// <summary>Parses fenced code, up to its closing fence or the end of the lines.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The opening fence's line.</param>
    /// <param name="fence">The fence.</param>
    /// <param name="indent">The fence's indent, which the code's lines lose.</param>
    /// <param name="blocks">Receives the block.</param>
    /// <returns>The line after the closing fence.</returns>
    private int ParseFencedCode(List<MarkdownLine> lines, int i, string fence, int indent, List<PdfBlock> blocks)
    {
        var code = new List<string>();
        i++;
        while (i < lines.Count && !(Indent(lines[i].Text) < CodeIndent && IsClosingFence(lines[i].Text.TrimStart(), fence)))
        {
            code.Add(Dedent(lines[i].Text, indent));
            i++;
        }

        blocks.Add(MakeCode(code));
        return Math.Min(i + 1, lines.Count);
    }

    /// <summary>Makes a code block: one paragraph whose lines break where the code's do, with its spacing kept.</summary>
    /// <param name="code">The code's lines.</param>
    /// <returns>The block.</returns>
    private PdfParagraph MakeCode(List<string> code)
    {
        var format = _options.CodeFamily is { } family ? new PdfCharacterFormat { Family = family } : null;
        var inlines = new List<PdfInline>();
        for (var i = 0; i < code.Count; i++)
        {
            if (i > 0)
            {
                inlines.Add(PdfLineBreak.Instance);
            }

            var indent = Indent(code[i]);
            var text = new string('\u00A0', indent) + code[i][indent..];
            inlines.Add(new PdfRun(text.Length == 0 ? "\u00A0" : text) { Format = format });
        }

        var paragraph = new PdfParagraphFormat { Shading = _options.CodeBlockShading, Padding = _options.CodeBlockPadding };
        return new(inlines) { Style = _options.CodeBlockStyle, Format = paragraph };
    }

    /// <summary>Parses a block quote, whose paragraphs take the quote style.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The first line.</param>
    /// <param name="depth">How deeply the lines are nested.</param>
    /// <param name="blocks">Receives the blocks.</param>
    /// <returns>The line after the quote.</returns>
    private int ParseQuote(List<MarkdownLine> lines, int i, int depth, List<PdfBlock> blocks)
    {
        var inner = new List<MarkdownLine>();
        while (i < lines.Count)
        {
            var trimmed = lines[i].Text.TrimStart();
            if (trimmed.StartsWith('>'))
            {
                var rest = trimmed[1..];
                inner.Add(lines[i] with { Text = rest.StartsWith(' ') ? rest[1..] : rest });
            }
            else if (trimmed.Length > 0 && inner.Count > 0 && !string.IsNullOrWhiteSpace(inner[^1].Text) && !StartsBlock(lines[i].Text))
            {
                inner.Add(lines[i]);
            }
            else
            {
                break;
            }

            i++;
        }

        foreach (var block in ParseBlocks(inner, depth + 1))
        {
            blocks.Add(block is PdfParagraph { Style: null } paragraph ? paragraph with { Style = _options.QuoteStyle } : block);
        }

        return i;
    }

    /// <summary>Parses a list of items with the same kind of marker.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The first item's line.</param>
    /// <param name="first">The first item's marker.</param>
    /// <param name="depth">How deeply the lines are nested.</param>
    /// <param name="blocks">Receives the list.</param>
    /// <returns>The line after the list.</returns>
    private int ParseList(List<MarkdownLine> lines, int i, ListMarker first, int depth, List<PdfBlock> blocks)
    {
        var items = new List<PdfListItem>();
        while (i < lines.Count && TryReadListMarker(lines[i].Text, out var marker) && marker.Ordered == first.Ordered && marker.Delimiter == first.Delimiter)
        {
            var body = new List<MarkdownLine> { lines[i] with { Text = lines[i].Text.Length > marker.ContentIndent ? lines[i].Text[marker.ContentIndent..] : string.Empty } };
            i = CollectItem(lines, i + 1, marker.ContentIndent, body);
            items.Add(new(ParseBlocks(body, depth + 1)));
        }

        blocks.Add(new PdfList(first.Ordered ? PdfListKind.Numbered : PdfListKind.Bullet, items) { Start = first.Ordered ? first.Start : 1 });
        return i;
    }

    /// <summary>Parses a block of raw HTML, which is shown as text or dropped, never interpreted.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The first line.</param>
    /// <param name="blocks">Receives the block.</param>
    /// <returns>The line after the HTML.</returns>
    private int ParseHtml(List<MarkdownLine> lines, int i, List<PdfBlock> blocks)
    {
        var start = lines[i].Number;
        var html = new List<PdfInline>();
        while (i < lines.Count && !string.IsNullOrWhiteSpace(lines[i].Text))
        {
            if (html.Count > 0)
            {
                html.Add(PdfLineBreak.Instance);
            }

            html.Add(new PdfRun(lines[i].Text));
            i++;
        }

        ReportHtml(start);
        if (!_options.OmitRawHtml)
        {
            blocks.Add(new PdfParagraph(html));
        }

        return i;
    }

    /// <summary>Notes raw HTML.</summary>
    /// <param name="line">The line.</param>
    private void ReportHtml(int line)
    {
        var shown = _options.OmitRawHtml ? "dropped" : "shown as text";
        Report(PdfMarkdownIssue.RawHtml, line, $"Raw HTML is never interpreted; it was {shown}.");
    }

    /// <summary>Notes nesting too deep, once.</summary>
    /// <param name="lines">The lines that are too deep.</param>
    private void ReportNesting(List<MarkdownLine> lines)
    {
        if (_nestingReported || lines.Count == 0)
        {
            return;
        }

        _nestingReported = true;
        Report(PdfMarkdownIssue.NestingTooDeep, lines[0].Number, $"Lists and quotes nest deeper than {_options.MaximumNesting} levels; the deeper content was shown as paragraphs.");
    }

    /// <summary>Parses a pipe table into a grid whose first row is its header.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The header row's line.</param>
    /// <param name="alignments">The alignment of each column.</param>
    /// <param name="blocks">Receives the grid.</param>
    /// <returns>The line after the table.</returns>
    private int ParseTable(List<MarkdownLine> lines, int i, List<PdfTextAlignment> alignments, List<PdfBlock> blocks)
    {
        var rows = new List<PdfGridRow> { MakeRow(lines[i], alignments) };
        const int HeaderAndDelimiterRows = 2;
        i += HeaderAndDelimiterRows;
        while (i < lines.Count && !string.IsNullOrWhiteSpace(lines[i].Text) && lines[i].Text.Contains('|', StringComparison.Ordinal))
        {
            rows.Add(MakeRow(lines[i], alignments));
            i++;
        }

        var columns = new PdfGridColumn[alignments.Count];
        Array.Fill(columns, PdfGridColumn.Star(1F));
        blocks.Add(new PdfGrid(columns, rows) { HeaderRows = 1, Lines = PdfBorderSide.Solid(GridLineWidth, PdfCanvasColor.Gray(GridLineGray)) });
        return i;
    }

    /// <summary>Makes a table row, with as many cells as the table has columns.</summary>
    /// <param name="line">The row's line.</param>
    /// <param name="alignments">The alignment of each column.</param>
    /// <returns>The row.</returns>
    private PdfGridRow MakeRow(MarkdownLine line, List<PdfTextAlignment> alignments)
    {
        var texts = SplitRow(line.Text);

        // Short rows are filled with empty cells, which a wide table of short rows would make without limit.
        // Taken from the gap, so that an unlimited budget does not overflow.
        var count = texts.Count + Math.Min(alignments.Count - texts.Count, _emptyCellsLeft);
        _emptyCellsLeft -= Math.Max(0, count - texts.Count);
        var cells = new PdfGridCell[count];
        for (var c = 0; c < cells.Length; c++)
        {
            var inlines = c < texts.Count ? ParseInlines(texts[c].Trim(), line.Number) : [];
            cells[c] = new([new PdfParagraph(inlines) { Format = new() { Alignment = alignments[c] } }]);
        }

        return new(cells);
    }
}
