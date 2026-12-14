// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace HyperPdfLibrary.Composition;

/// <summary>Parses Markdown into composition blocks: the block structure here, and inline content in the other part.</summary>
[DebuggerDisplay("MarkdownParser: {Diagnostics.Count} notes")]
internal sealed partial class MarkdownParser
{
    /// <summary>The indent from which a line is indented code.</summary>
    private const int CodeIndent = 4;

    /// <summary>The fewest characters of a fence or thematic break.</summary>
    private const int FenceLength = 3;

    /// <summary>The most digits of an ordered list number.</summary>
    private const int MaximumNumberDigits = 9;

    /// <summary>The deepest heading level.</summary>
    private const int DeepestHeading = 6;

    /// <summary>The base of list numbers.</summary>
    private const int DecimalBase = 10;

    /// <summary>The length of a two-character marker, such as <c>]:</c>, <c>~~</c> or <c>**</c>.</summary>
    private const int MarkerPair = 2;

    /// <summary>The length of a three-character emphasis run, <c>***</c>, which is both strong and emphasised.</summary>
    private const int MarkerTriple = 3;

    /// <summary>The level of a heading underlined with hyphens.</summary>
    private const int SecondLevel = 2;

    /// <summary>The width of a table's grid lines.</summary>
    private const float GridLineWidth = 0.5F;

    /// <summary>The grey of a table's grid lines.</summary>
    private const float GridLineGray = 0.6F;

    /// <summary>The options.</summary>
    private readonly PdfMarkdownOptions _options;

    /// <summary>Cancels the conversion.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The footnote definitions, by label.</summary>
    private readonly Dictionary<string, List<MarkdownLine>> _footnotes = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The footnote definitions already converted, by label.</summary>
    private readonly Dictionary<string, ParsedNote> _footnoteBlocks = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The link reference definitions, by label.</summary>
    private readonly Dictionary<string, (string Url, string? Title)> _references = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The link references used so far; a second use of one copies its address again.</summary>
    private readonly HashSet<string> _usedReferences = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>How many headings have each bookmark name, for making names unique.</summary>
    private readonly Dictionary<string, int> _slugs = [with(StringComparer.Ordinal)];

    /// <summary>The footnotes being parsed, so that none is parsed inside itself.</summary>
    private readonly HashSet<string> _openFootnotes = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether a note about nesting was given.</summary>
    private bool _nestingReported;

    /// <summary>The empty cells short table rows may still be filled with.</summary>
    private int _emptyCellsLeft;

    /// <summary>The characters that repeated link references and footnotes may still copy.</summary>
    private int _copyBudget;

    /// <summary>Initializes a new instance of the <see cref="MarkdownParser"/> class.</summary>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels the conversion.</param>
    internal MarkdownParser(PdfMarkdownOptions options, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaximumTableColumns, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaximumEmptyTableCells, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaximumRepeatedCharacters, nameof(options));
        _options = options;
        _cancellationToken = cancellationToken;
        _emptyCellsLeft = options.MaximumEmptyTableCells;
        _copyBudget = options.MaximumRepeatedCharacters;
    }

    /// <summary>Gets the notes.</summary>
    internal List<PdfMarkdownDiagnostic> Diagnostics { get; } = [];

    /// <summary>Parses a whole document.</summary>
    /// <param name="markdown">The Markdown.</param>
    /// <returns>The blocks.</returns>
    internal List<PdfBlock> Parse(string markdown)
    {
        var lines = new List<MarkdownLine>();
        var number = 1;
        foreach (var range in markdown.AsSpan().EnumerateLines())
        {
            lines.Add(new(range.ToString().Replace("\t", "    ", StringComparison.Ordinal), number));
            number++;
        }

        lines = CollectDefinitions(lines);
        return ParseBlocks(lines, 0);
    }

    /// <summary>Counts a line's leading spaces.</summary>
    /// <param name="text">The line.</param>
    /// <returns>The count.</returns>
    private static int Indent(string text)
    {
        var i = 0;
        while (i < text.Length && text[i] == ' ')
        {
            i++;
        }

        return i;
    }

    /// <summary>Removes up to a number of leading spaces.</summary>
    /// <param name="text">The line.</param>
    /// <param name="count">The most spaces to remove.</param>
    /// <returns>The line without them.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Dedent(string text, int count) => text[Math.Min(count, Indent(text))..];

    /// <summary>Determines whether a line is a thematic break: three or more of one of <c>-</c>, <c>*</c> or <c>_</c>.</summary>
    /// <param name="text">The line, without its indent.</param>
    /// <returns><see langword="true"/> for a break.</returns>
    private static bool IsThematicBreak(string text)
    {
        if (text.Length == 0 || text[0] is not ('-' or '*' or '_'))
        {
            return false;
        }

        var count = 0;
        foreach (var c in text)
        {
            if (c == text[0])
            {
                count++;
            }
            else if (c != ' ')
            {
                return false;
            }
        }

        return count >= FenceLength;
    }

    /// <summary>Reads an ATX heading such as <c>## Title</c>.</summary>
    /// <param name="text">The line, without its indent.</param>
    /// <param name="level">The heading level.</param>
    /// <param name="content">The heading's text, without closing hashes.</param>
    /// <returns><see langword="true"/> for a heading.</returns>
    private static bool TryReadHeading(string text, out int level, out string content)
    {
        level = 0;
        while (level < text.Length && text[level] == '#')
        {
            level++;
        }

        content = string.Empty;
        if (level is 0 or > DeepestHeading || (level < text.Length && text[level] != ' '))
        {
            return false;
        }

        content = text[level..].Trim().TrimEnd('#').TrimEnd();
        return true;
    }

    /// <summary>Reads a code fence such as <c>```csharp</c>.</summary>
    /// <param name="text">The line, without its indent.</param>
    /// <param name="fence">The fence characters.</param>
    /// <returns><see langword="true"/> for a fence.</returns>
    private static bool TryReadFence(string text, out string fence)
    {
        fence = string.Empty;
        if (text.Length < FenceLength || text[0] is not ('`' or '~'))
        {
            return false;
        }

        var length = 0;
        while (length < text.Length && text[length] == text[0])
        {
            length++;
        }

        if (length < FenceLength || (text[0] == '`' && text[length..].Contains('`', StringComparison.Ordinal)))
        {
            return false;
        }

        fence = text[..length];
        return true;
    }

    /// <summary>Determines whether a line closes a code fence: the fence's character, at least as many times, and nothing else.</summary>
    /// <param name="text">The line, without its indent.</param>
    /// <param name="fence">The opening fence.</param>
    /// <returns><see langword="true"/> when it closes the fence.</returns>
    private static bool IsClosingFence(string text, string fence)
    {
        var trimmed = text.TrimEnd();
        return trimmed.Length >= fence.Length && trimmed.AsSpan().TrimStart(fence[0]).IsEmpty;
    }

    /// <summary>Reads a list item's marker.</summary>
    /// <param name="text">The line.</param>
    /// <param name="marker">The marker found.</param>
    /// <returns><see langword="true"/> for a list item.</returns>
    private static bool TryReadListMarker(string text, out ListMarker marker)
    {
        marker = default;
        var indent = Indent(text);
        if (indent >= CodeIndent || indent >= text.Length)
        {
            return false;
        }

        var ordered = char.IsAsciiDigit(text[indent]);
        var at = ReadNumber(text, indent, out var start);
        var delimiter = at < text.Length ? text[at] : '\0';
        if (!IsListDelimiter(ordered, delimiter) || (at + 1 < text.Length && text[at + 1] != ' '))
        {
            return false;
        }

        var content = at + 1;
        var spaces = Math.Min(Indent(text[content..]), CodeIndent);
        marker = new(ordered, delimiter, start, content + (spaces is 0 or CodeIndent ? 1 : spaces));
        return true;
    }

    /// <summary>Determines whether a character can follow a list number, or be a bullet.</summary>
    /// <param name="ordered">Whether the list is numbered.</param>
    /// <param name="delimiter">The character.</param>
    /// <returns><see langword="true"/> for a period or parenthesis after a number, and a hyphen, star or plus as a bullet.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsListDelimiter(bool ordered, char delimiter) => ordered ? delimiter is '.' or ')' : delimiter is '-' or '*' or '+';

    /// <summary>Reads the digits of an ordered list number, up to nine of them.</summary>
    /// <param name="text">The line.</param>
    /// <param name="at">Where the digits start.</param>
    /// <param name="number">The number, or 0 when there are no digits.</param>
    /// <returns>The place after the digits.</returns>
    private static int ReadNumber(string text, int at, out int number)
    {
        number = 0;
        var first = at;
        while (at < text.Length && char.IsAsciiDigit(text[at]) && at - first < MaximumNumberDigits)
        {
            number = (number * DecimalBase) + (text[at] - '0');
            at++;
        }

        return at;
    }

    /// <summary>Determines whether a line continues a footnote definition: indented, or blank before an indented line.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="next">The line to test.</param>
    /// <returns><see langword="true"/> when the line belongs to the footnote.</returns>
    private static bool ContinuesFootnote(List<MarkdownLine> lines, int next)
    {
        if (next >= lines.Count)
        {
            return false;
        }

        if (Indent(lines[next].Text) >= CodeIndent)
        {
            return true;
        }

        return lines[next].Text.Length == 0 && next + 1 < lines.Count && Indent(lines[next + 1].Text) >= CodeIndent;
    }

    /// <summary>Follows the fence state of a line: opening or closing a code fence.</summary>
    /// <param name="text">The line.</param>
    /// <param name="fence">The open fence, or <see langword="null"/>; it changes as the line opens or closes one.</param>
    private static void TrackFence(string text, ref string? fence)
    {
        if (Indent(text) >= CodeIndent)
        {
            return;
        }

        var trimmed = text.TrimStart();
        if (fence is not null)
        {
            fence = IsClosingFence(trimmed, fence) ? null : fence;
            return;
        }

        fence = TryReadFence(trimmed, out var marker) ? marker : null;
    }

    /// <summary>Determines whether a line starts a block that ends a paragraph.</summary>
    /// <param name="text">The line.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool StartsBlock(string text)
    {
        var indent = Indent(text);
        if (indent >= CodeIndent)
        {
            return false;
        }

        var trimmed = text[indent..];
        return trimmed.StartsWith('>') || TryReadHeading(trimmed, out _, out _) || TryReadFence(trimmed, out _) || IsThematicBreak(trimmed)
            || (TryReadListMarker(text, out var marker) && (!marker.Ordered || marker.Start == 1) && text.Length > marker.ContentIndent)
            || IsHtmlBlockStart(trimmed);
    }

    /// <summary>Determines whether a line starts a raw HTML block: it starts with a tag, comment or declaration that is not an autolink.</summary>
    /// <param name="text">The line, without its indent.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool IsHtmlBlockStart(string text)
    {
        if (!IsHtmlStart(text))
        {
            return false;
        }

        var close = text.IndexOf('>', StringComparison.Ordinal);
        return close < 0 || !TryReadAutolink(text[1..close], out _);
    }

    /// <summary>Determines whether a line starts raw HTML.</summary>
    /// <param name="text">The line, without its indent.</param>
    /// <returns><see langword="true"/> when it starts with a tag, comment or declaration.</returns>
    private static bool IsHtmlStart(string text) => text.Length > 1 && text[0] == '<' && (char.IsAsciiLetter(text[1]) || text[1] is '/' or '!' or '?');

    /// <summary>Makes a heading's bookmark name the way GitHub does: lower case, punctuation removed, spaces as hyphens.</summary>
    /// <param name="text">The heading's text.</param>
    /// <returns>The name.</returns>
    private static string Slug(string text)
    {
        var slug = new StringBuilder(text.Length);
        foreach (var c in text.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                _ = slug.Append(c);
            }
            else if (c == ' ')
            {
                _ = slug.Append('-');
            }
        }

        return slug.ToString();
    }

    /// <summary>Gives a note.</summary>
    /// <param name="issue">What it is about.</param>
    /// <param name="line">The line.</param>
    /// <param name="message">What happened.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Report(PdfMarkdownIssue issue, int line, string message) => Diagnostics.Add(new(issue, line, message));

    /// <summary>Takes the footnote and link reference definitions out of the document, outside code.</summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The lines that are left.</returns>
    private List<MarkdownLine> CollectDefinitions(List<MarkdownLine> lines)
    {
        var kept = new List<MarkdownLine>(lines.Count);
        string? fence = null;
        for (var i = 0; i < lines.Count; i++)
        {
            TrackFence(lines[i].Text, ref fence);
            if (fence is null && Indent(lines[i].Text) < CodeIndent && TryTakeDefinition(lines, ref i))
            {
                continue;
            }

            kept.Add(lines[i]);
        }

        return kept;
    }

    /// <summary>Takes a footnote or link reference definition that starts at a line.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="i">The line; it moves to the definition's last line.</param>
    /// <returns><see langword="true"/> when the line starts a definition.</returns>
    private bool TryTakeDefinition(List<MarkdownLine> lines, ref int i)
    {
        var text = lines[i].Text.TrimStart();
        var close = text.IndexOf("]:", StringComparison.Ordinal);
        if (!text.StartsWith('[') || close < MarkerPair)
        {
            return false;
        }

        var label = text[1..close];
        var rest = text[(close + MarkerPair)..].Trim();
        if (label.StartsWith('^'))
        {
            var body = new List<MarkdownLine> { new(rest, lines[i].Number) };
            while (ContinuesFootnote(lines, i + 1))
            {
                i++;
                body.Add(lines[i] with { Text = Dedent(lines[i].Text, CodeIndent) });
            }

            _ = _footnotes.TryAdd(label[1..], body);
            return true;
        }

        return TryAddReference(label, rest);
    }

    /// <summary>Records a link reference definition such as <c>[label]: https://example.com "Title"</c>.</summary>
    /// <param name="label">The label.</param>
    /// <param name="rest">The destination and title.</param>
    /// <returns><see langword="true"/> when it is a definition.</returns>
    private bool TryAddReference(string label, string rest)
    {
        if (rest.Length == 0 || label.Contains(']', StringComparison.Ordinal))
        {
            return false;
        }

        var space = rest.IndexOf(' ', StringComparison.Ordinal);
        var url = (space < 0 ? rest : rest[..space]).Trim('<', '>');
        var title = space < 0 ? null : rest[(space + 1)..].Trim().Trim('"', '\'', '(', ')');
        _ = _references.TryAdd(label, (url, title));
        return true;
    }

    /// <summary>A list item's marker.</summary>
    /// <param name="Ordered">Whether the list is numbered.</param>
    /// <param name="Delimiter">The bullet, or the character after the number.</param>
    /// <param name="Start">The number.</param>
    /// <param name="ContentIndent">Where the item's content starts.</param>
    private readonly record struct ListMarker(bool Ordered, char Delimiter, int Start, int ContentIndent);

    /// <summary>A footnote definition that has been converted.</summary>
    /// <param name="Blocks">Its blocks.</param>
    /// <param name="Length">The characters of its lines.</param>
    private sealed record ParsedNote(List<PdfBlock> Blocks, int Length);
}
