// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;

namespace HyperPdfLibrary.Composition;

/// <content>Parses inline content: emphasis, code spans, links, images, footnote references and breaks.</content>
internal sealed partial class MarkdownParser
{
    /// <summary>The URL schemes a link may not use, because following them could run code or reach local files.</summary>
    private static readonly HashSet<string> UnsafeSchemes = [with(StringComparer.OrdinalIgnoreCase), "javascript", "vbscript", "data", "file"];

    /// <summary>The characters that end a link destination inside parentheses.</summary>
    private static readonly SearchValues<char> DestinationEnds = SearchValues.Create(" \n");

    /// <summary>The characters that end the part of a URL a scheme can be in.</summary>
    private static readonly SearchValues<char> SchemeEnds = SearchValues.Create("/?#");

    /// <summary>The URL schemes of remote images.</summary>
    private static readonly HashSet<string> RemoteSchemes = [with(StringComparer.OrdinalIgnoreCase), "http", "https", "ftp", "data"];

    /// <summary>Gets the plain text of inline Markdown, for alternative text and bookmark names.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without markup characters.</returns>
    private static string PlainText(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is not ('*' or '_' or '`' or '~' or '[' or ']' or '\\'))
            {
                _ = plain.Append(c == '\n' ? ' ' : c);
            }
        }

        return plain.ToString().Trim();
    }

    /// <summary>Finds a URL's scheme, such as <c>https</c>.</summary>
    /// <param name="url">The URL.</param>
    /// <returns>The scheme, or empty for a relative URL.</returns>
    private static string Scheme(string url)
    {
        var colon = url.IndexOf(':', StringComparison.Ordinal);
        var stop = url.AsSpan().IndexOfAny(SchemeEnds);
        return colon > 0 && (stop < 0 || colon < stop) ? url[..colon].Trim() : string.Empty;
    }

    /// <summary>Counts how many times a character repeats from a place.</summary>
    /// <param name="text">The text.</param>
    /// <param name="at">The place.</param>
    /// <returns>The count.</returns>
    private static int RunLength(string text, int at)
    {
        var end = at;
        while (end < text.Length && text[end] == text[at])
        {
            end++;
        }

        return end - at;
    }

    /// <summary>Finds the closing run of an emphasis or strikethrough delimiter.</summary>
    /// <param name="text">The text.</param>
    /// <param name="from">Where to start looking.</param>
    /// <param name="delimiter">The delimiter character.</param>
    /// <param name="length">The run length to close.</param>
    /// <returns>The closing run's place, or -1.</returns>
    private static int FindCloser(string text, int from, char delimiter, int length)
    {
        for (var i = from; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
                continue;
            }

            if (text[i] == '`')
            {
                i = SkipCodeSpan(text, i);
                continue;
            }

            var run = text[i] == delimiter ? RunLength(text, i) : 0;
            var closes = run == length && !char.IsWhiteSpace(text[i - 1]) && (delimiter != '_' || i + run >= text.Length || !char.IsLetterOrDigit(text[i + run]));
            if (closes)
            {
                return i;
            }

            i += Math.Max(run - 1, 0);
        }

        return -1;
    }

    /// <summary>Skips a code span, so its content is not read as other markup.</summary>
    /// <param name="text">The text.</param>
    /// <param name="at">The span's first backtick.</param>
    /// <returns>The span's last backtick, or <paramref name="at"/> when the backticks do not open a span.</returns>
    private static int SkipCodeSpan(string text, int at)
    {
        var length = RunLength(text, at);
        var close = FindBackticks(text, at + length, length);
        return close < 0 ? at + length - 1 : close + length - 1;
    }

    /// <summary>Finds a run of exactly some backticks.</summary>
    /// <param name="text">The text.</param>
    /// <param name="from">Where to start looking.</param>
    /// <param name="length">The run length.</param>
    /// <returns>The run's place, or -1.</returns>
    private static int FindBackticks(string text, int from, int length)
    {
        for (var i = from; i < text.Length; i++)
        {
            if (text[i] != '`')
            {
                continue;
            }

            var run = RunLength(text, i);
            if (run == length)
            {
                return i;
            }

            i += run - 1;
        }

        return -1;
    }

    /// <summary>Finds the bracket that closes one, counting nested brackets and skipping escapes and code.</summary>
    /// <param name="text">The text.</param>
    /// <param name="open">The opening bracket.</param>
    /// <param name="openChar">The opening character.</param>
    /// <param name="closeChar">The closing character.</param>
    /// <returns>The closing bracket's place, or -1.</returns>
    private static int FindMatching(string text, int open, char openChar, char closeChar)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\\')
            {
                i++;
            }
            else if (c == '`' && openChar == '[')
            {
                i = SkipCodeSpan(text, i);
            }
            else if (c == openChar)
            {
                depth++;
            }
            else if (c == closeChar)
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>Makes the character format of an inline format.</summary>
    /// <param name="format">The inline format.</param>
    /// <param name="codeFamily">The code font family, or <see langword="null"/>.</param>
    /// <returns>The character format, or <see langword="null"/> for plain text.</returns>
    private static PdfCharacterFormat? ToCharacterFormat(InlineFormat format, PdfFontFamily? codeFamily)
    {
        if (format == default)
        {
            return null;
        }

        return new() { Bold = format.Bold ? true : null, Italic = format.Italic ? true : null, Strikeout = format.Strike ? true : null, Family = format.Code ? codeFamily : null };
    }

    /// <summary>Determines whether a run of emphasis delimiters can open emphasis: it is followed by text, an underscore is not inside a word, and strikethrough takes exactly two tildes.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The run's first delimiter.</param>
    /// <param name="length">The run's length, at most three.</param>
    /// <returns><see langword="true"/> when it can open.</returns>
    private static bool OpensEmphasis(string text, int i, int length)
    {
        var delimiter = text[i];
        if (i + length >= text.Length || char.IsWhiteSpace(text[i + length]))
        {
            return false;
        }

        return delimiter == '~' ? length == MarkerPair : delimiter != '_' || i == 0 || !char.IsLetterOrDigit(text[i - 1]);
    }

    /// <summary>Reads an autolink's address: a URL with a scheme, or an email address.</summary>
    /// <param name="inside">The text between the angle brackets.</param>
    /// <param name="address">The link's address, with <c>mailto:</c> before an email address.</param>
    /// <returns><see langword="true"/> for an autolink.</returns>
    private static bool TryReadAutolink(string inside, out string address)
    {
        address = inside;
        if (inside.Length == 0 || inside.Contains(' ', StringComparison.Ordinal))
        {
            return false;
        }

        if (Scheme(inside).Length > 0)
        {
            return true;
        }

        address = $"mailto:{inside}";
        return inside.Contains('@', StringComparison.Ordinal);
    }

    /// <summary>Reads an inline link's destination and title: <c>(url "title")</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="open">The opening parenthesis.</param>
    /// <param name="url">The destination.</param>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    /// <param name="end">The place after the closing parenthesis.</param>
    /// <returns><see langword="true"/> when the parentheses close.</returns>
    private static bool TryReadDestination(string text, int open, out string url, out string? title, out int end)
    {
        (url, title, end) = (string.Empty, null, open);
        var close = FindMatching(text, open, '(', ')');
        if (close < 0)
        {
            return false;
        }

        var inside = text[(open + 1)..close].Trim();
        var space = inside.AsSpan().IndexOfAny(DestinationEnds);
        url = (space < 0 ? inside : inside[..space]).Trim('<', '>');
        title = space < 0 ? null : inside[(space + 1)..].Trim().Trim('"', '\'');
        end = close + 1;
        return true;
    }

    /// <summary>Parses inline Markdown.</summary>
    /// <param name="text">The text, with soft line breaks as <c>\n</c>.</param>
    /// <param name="line">The line the text starts on.</param>
    /// <returns>The inlines.</returns>
    private List<PdfInline> ParseInlines(string text, int line)
    {
        var output = new List<PdfInline>();
        var state = new InlineState(output, line);
        ParseInto(text, default, ref state);
        return output;
    }

    /// <summary>Parses inline Markdown into the output.</summary>
    /// <param name="text">The text.</param>
    /// <param name="format">The format the text has.</param>
    /// <param name="state">Where the inlines go.</param>
    private void ParseInto(string text, InlineFormat format, ref InlineState state)
    {
        var buffer = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            var next = ParseSpecial(text, i, format, buffer, ref state);
            if (next > i)
            {
                i = next;
                continue;
            }

            _ = buffer.Append(text[i]);
            i++;
        }

        Flush(buffer, format, ref state);
    }

    /// <summary>Parses markup at a place, if there is any.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The place.</param>
    /// <param name="format">The format the text has.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after the markup, or <paramref name="i"/> when the character is plain text.</returns>
    private int ParseSpecial(string text, int i, InlineFormat format, StringBuilder buffer, ref InlineState state) => text[i] switch
    {
        '\\' => ParseEscape(text, i, format, buffer, ref state),
        '\n' => ParseSoftBreak(i, format, buffer, ref state),
        '`' => ParseCode(text, i, format, buffer, ref state),
        '*' or '_' or '~' => ParseEmphasis(text, i, format, buffer, ref state),
        '!' when i + 1 < text.Length && text[i + 1] == '[' => ParseImage(text, i, format, buffer, ref state),
        '[' => ParseBracket(text, i, format, buffer, ref state),
        '<' => ParseAngle(text, i, format, buffer, ref state),
        _ => i,
    };

    /// <summary>Adds the plain text gathered so far as a run.</summary>
    /// <param name="buffer">The text.</param>
    /// <param name="format">Its format.</param>
    /// <param name="state">Where the run goes.</param>
    private void Flush(StringBuilder buffer, InlineFormat format, ref InlineState state)
    {
        if (buffer.Length == 0)
        {
            return;
        }

        state.Output.Add(new PdfRun(buffer.ToString()) { Format = ToCharacterFormat(format, _options.CodeFamily) });
        _ = buffer.Clear();
    }

    /// <summary>Parses a backslash: an escaped punctuation character, or a hard line break before a line end.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The backslash.</param>
    /// <param name="format">The format.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after the escape.</returns>
    private int ParseEscape(string text, int i, InlineFormat format, StringBuilder buffer, ref InlineState state)
    {
        if (i + 1 >= text.Length)
        {
            return i;
        }

        if (text[i + 1] == '\n')
        {
            Flush(buffer, format, ref state);
            state.Output.Add(PdfLineBreak.Instance);
            state.Line++;
            return i + MarkerPair;
        }

        if (!char.IsAsciiLetterOrDigit(text[i + 1]) && !char.IsWhiteSpace(text[i + 1]))
        {
            _ = buffer.Append(text[i + 1]);
            return i + MarkerPair;
        }

        return i;
    }

    /// <summary>Parses a line end: a hard break after two spaces, and a space otherwise.</summary>
    /// <param name="i">The line end.</param>
    /// <param name="format">The format.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after the line end.</returns>
    private int ParseSoftBreak(int i, InlineFormat format, StringBuilder buffer, ref InlineState state)
    {
        state.Line++;
        var hard = buffer.Length >= MarkerPair && buffer[^1] == ' ' && buffer[^MarkerPair] == ' ';
        while (buffer.Length > 0 && buffer[^1] == ' ')
        {
            _ = buffer.Remove(buffer.Length - 1, 1);
        }

        if (!hard)
        {
            _ = buffer.Append(' ');
            return i + 1;
        }

        Flush(buffer, format, ref state);
        state.Output.Add(PdfLineBreak.Instance);
        return i + 1;
    }

    /// <summary>Parses a code span.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The first backtick.</param>
    /// <param name="format">The format.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after the span, or after the backticks when they open none.</returns>
    private int ParseCode(string text, int i, InlineFormat format, StringBuilder buffer, ref InlineState state)
    {
        var length = RunLength(text, i);
        var close = FindBackticks(text, i + length, length);
        if (close < 0)
        {
            _ = buffer.Append('`', length);
            return i + length;
        }

        var code = text[(i + length)..close].Replace('\n', ' ');
        code = code.Length > 2 && code[0] == ' ' && code[^1] == ' ' && !string.IsNullOrWhiteSpace(code) ? code[1..^1] : code;
        Flush(buffer, format, ref state);
        _ = buffer.Append(code);
        Flush(buffer, format with { Code = true }, ref state);
        return close + length;
    }

    /// <summary>Parses emphasis, strong emphasis or strikethrough, or keeps the delimiters as text when nothing closes them.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The first delimiter.</param>
    /// <param name="format">The format.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after the closing delimiters, or after the opening ones when they stay text.</returns>
    private int ParseEmphasis(string text, int i, InlineFormat format, StringBuilder buffer, ref InlineState state)
    {
        var delimiter = text[i];
        var length = Math.Min(RunLength(text, i), MarkerTriple);
        var close = OpensEmphasis(text, i, length) ? FindCloser(text, i + length, delimiter, length) : -1;
        if (close < 0)
        {
            _ = buffer.Append(delimiter, RunLength(text, i));
            return i + RunLength(text, i);
        }

        Flush(buffer, format, ref state);
        var inner = delimiter == '~'
            ? format with { Strike = true }
            : format with { Italic = format.Italic || length != MarkerPair, Bold = format.Bold || length >= MarkerPair };
        ParseInto(text[(i + length)..close], inner, ref state);
        return close + length;
    }

    /// <summary>Parses an image, which the resolver supplies, or shows its alternative text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The exclamation mark.</param>
    /// <param name="format">The format.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after the image, or <paramref name="i"/> when it is not one.</returns>
    private int ParseImage(string text, int i, InlineFormat format, StringBuilder buffer, ref InlineState state)
    {
        if (!TryReadLink(text, i + 1, out var label, out var url, out var title, out var end))
        {
            return i;
        }

        Flush(buffer, format, ref state);
        var alternative = PlainText(label);
        var inline = ResolveImage(url, alternative, title, state.Line);
        state.Output.Add(inline ?? new PdfRun($"[{alternative}]") { Format = ToCharacterFormat(format with { Italic = true }, null) });
        return end;
    }

    /// <summary>Asks the resolver for an image, refusing remote ones the options do not allow.</summary>
    /// <param name="url">The image's address.</param>
    /// <param name="alternative">Its alternative text.</param>
    /// <param name="title">Its title.</param>
    /// <param name="line">The line, for notes.</param>
    /// <returns>The image, or <see langword="null"/> when it is not supplied.</returns>
    private PdfInline? ResolveImage(string url, string alternative, string? title, int line)
    {
        if (RemoteSchemes.Contains(Scheme(url)) && !_options.AllowRemoteImages)
        {
            Report(PdfMarkdownIssue.RemoteAsset, line, $"The image '{url}' is remote, which the options do not allow; its alternative text was shown.");
            return null;
        }

        if (_options.ResolveImage?.Invoke(new(url, alternative, title)) is { } image)
        {
            return image;
        }

        Report(PdfMarkdownIssue.MissingAsset, line, $"The image '{url}' was not supplied; its alternative text was shown.");
        return null;
    }

    /// <summary>Parses a bracket: a footnote reference, a link, or plain text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The bracket.</param>
    /// <param name="format">The format.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after what was parsed, or <paramref name="i"/> for a plain bracket.</returns>
    private int ParseBracket(string text, int i, InlineFormat format, StringBuilder buffer, ref InlineState state)
    {
        if (i + 1 < text.Length && text[i + 1] == '^')
        {
            return ParseFootnote(text, i, format, buffer, ref state);
        }

        // Links do not hold links, which also keeps a run of brackets from recursing once for each pair.
        if (state.InLink || !TryReadLink(text, i, out var label, out var url, out var title, out var end))
        {
            return i;
        }

        Flush(buffer, format, ref state);
        var content = new List<PdfInline>();
        var inner = new InlineState(content, state.Line) { InLink = true };
        ParseInto(label, format, ref inner);
        var target = MakeTarget(url, state.Line);
        if (target is null)
        {
            state.Output.AddRange(content);
            return end;
        }

        state.Output.Add(new PdfHyperlink(target, content) { Description = title ?? PlainText(label) });
        return end;
    }

    /// <summary>Makes a link's target, refusing schemes that could run code and links that lead nowhere.</summary>
    /// <param name="url">The URL.</param>
    /// <param name="line">The line, for notes.</param>
    /// <returns>The target, or <see langword="null"/> when only the link's text is shown.</returns>
    private PdfLinkTarget? MakeTarget(string url, int line)
    {
        var isBookmark = url.StartsWith('#');

        // [text]() and [text](#) name no place to go.
        if (string.IsNullOrWhiteSpace(isBookmark ? url[1..] : url))
        {
            return null;
        }

        if (isBookmark)
        {
            return PdfLinkTarget.ToBookmark(url[1..]);
        }

        if (UnsafeSchemes.Contains(Scheme(url)))
        {
            Report(PdfMarkdownIssue.UnsafeLink, line, $"The link '{url}' uses a scheme that could run code or reach local files; its text was shown without the link.");
            return null;
        }

        return PdfLinkTarget.ToUri(url);
    }

    /// <summary>Reads a link's label and destination: inline <c>[text](url "title")</c>, full <c>[text][ref]</c>, collapsed <c>[text][]</c> or shortcut <c>[text]</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="open">The opening bracket.</param>
    /// <param name="label">The link text.</param>
    /// <param name="url">The destination.</param>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    /// <param name="end">The place after the link.</param>
    /// <returns><see langword="true"/> for a link.</returns>
    private bool TryReadLink(string text, int open, out string label, out string url, out string? title, out int end)
    {
        (label, url, title, end) = (string.Empty, string.Empty, null, open);
        var close = FindMatching(text, open, '[', ']');
        if (close < 0)
        {
            return false;
        }

        label = text[(open + 1)..close];
        if (close + 1 < text.Length && text[close + 1] == '(')
        {
            return TryReadDestination(text, close + 1, out url, out title, out end);
        }

        var reference = label;
        end = close + 1;
        if (close + 1 < text.Length && text[close + 1] == '[' && FindMatching(text, close + 1, '[', ']') is var refClose and > 0)
        {
            reference = refClose == close + MarkerPair ? label : text[(close + MarkerPair)..refClose];
            end = refClose + 1;
        }

        return TryUseReference(reference.Trim(), out url, out title);
    }

    /// <summary>Reads a link reference definition for one use of it.</summary>
    /// <param name="name">The reference's label.</param>
    /// <param name="url">The destination.</param>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when there is no definition, or it has been repeated too much.</returns>
    private bool TryUseReference(string name, out string url, out string? title)
    {
        (url, title) = (string.Empty, null);
        if (!_references.TryGetValue(name, out var definition))
        {
            return false;
        }

        if (!_usedReferences.Add(name) && !TryCopy(definition.Url.Length + (definition.Title?.Length ?? 0)))
        {
            Report(PdfMarkdownIssue.UnsafeLink, 0, $"The link reference '{name}' repeats too much text; this use of it was shown as text.");
            return false;
        }

        (url, title) = definition;
        return true;
    }

    /// <summary>
    /// Takes repeated text from the budget. A short reference can stand for a long address or note, so a small file that
    /// repeats one often could otherwise ask for any amount of output.
    /// </summary>
    /// <param name="length">The characters the repeat copies.</param>
    /// <returns><see langword="false"/> when the document has repeated as much as it may.</returns>
    private bool TryCopy(int length)
    {
        _copyBudget -= length;
        return _copyBudget >= 0;
    }

    /// <summary>Parses a footnote reference, <c>[^label]</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The bracket.</param>
    /// <param name="format">The format.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after the reference, or <paramref name="i"/> when it is not one.</returns>
    private int ParseFootnote(string text, int i, InlineFormat format, StringBuilder buffer, ref InlineState state)
    {
        var close = text.IndexOf(']', i);
        if (close < 0)
        {
            return i;
        }

        var label = text[(i + MarkerPair)..close];
        if (!_footnotes.TryGetValue(label, out var lines))
        {
            Report(PdfMarkdownIssue.MissingFootnote, state.Line, $"The footnote '{label}' has no definition; it was shown as text.");
            return i;
        }

        List<PdfBlock> blocks;
        if (_footnoteBlocks.TryGetValue(label, out var parsed))
        {
            // Every reference lays its note out again.
            if (!TryCopy(parsed.Length))
            {
                Report(PdfMarkdownIssue.MissingFootnote, state.Line, $"The footnote '{label}' is repeated too often; this reference was shown as text.");
                return i;
            }

            blocks = parsed.Blocks;
        }
        else if (!TryParseNote(label, lines, state.Line, out blocks))
        {
            return i;
        }

        Flush(buffer, format, ref state);
        state.Output.Add(new PdfFootnote(blocks));
        return close + 1;
    }

    /// <summary>Parses a footnote's text the first time it is referred to.</summary>
    /// <param name="label">The footnote's label.</param>
    /// <param name="lines">Its lines.</param>
    /// <param name="line">The line of the reference, for notes.</param>
    /// <param name="blocks">The footnote's blocks.</param>
    /// <returns><see langword="false"/> when the reference stays as text.</returns>
    private bool TryParseNote(string label, List<MarkdownLine> lines, int line, out List<PdfBlock> blocks)
    {
        // A note that refers back to itself has no end, and each new note in a chain is one more level of recursion.
        var cycle = _openFootnotes.Contains(label);
        if (cycle || _openFootnotes.Count > _options.MaximumNesting)
        {
            var issue = cycle ? PdfMarkdownIssue.MissingFootnote : PdfMarkdownIssue.NestingTooDeep;
            var reason = cycle ? "is inside its own note" : "is in a chain of notes that is too deep";
            Report(issue, line, $"The footnote '{label}' {reason}; it was shown as text.");
            blocks = [];
            return false;
        }

        _ = _openFootnotes.Add(label);
        blocks = ParseBlocks(lines, 1);
        _ = _openFootnotes.Remove(label);
        var length = 0;
        foreach (var body in lines)
        {
            length += body.Text.Length;
        }

        _footnoteBlocks.Add(label, new(blocks, length));
        return true;
    }

    /// <summary>Parses an angle bracket: an autolink such as <c>&lt;https://example.com&gt;</c>, raw HTML, or plain text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="i">The angle bracket.</param>
    /// <param name="format">The format.</param>
    /// <param name="buffer">The plain text not yet added.</param>
    /// <param name="state">Where the inlines go.</param>
    /// <returns>The place after what was parsed, or <paramref name="i"/> for a plain bracket.</returns>
    private int ParseAngle(string text, int i, InlineFormat format, StringBuilder buffer, ref InlineState state)
    {
        var close = text.IndexOf('>', i);
        if (close < 0)
        {
            return i;
        }

        var inside = text[(i + 1)..close];
        if (TryReadAutolink(inside, out var address))
        {
            Flush(buffer, format, ref state);
            var target = MakeTarget(address, state.Line);
            List<PdfInline> content = [new PdfRun(inside) { Format = ToCharacterFormat(format, null) }];
            state.Output.AddRange(target is null ? content : [new PdfHyperlink(target, content)]);
            return close + 1;
        }

        if (!IsHtmlStart(text[i..]))
        {
            return i;
        }

        ReportHtml(state.Line);
        if (!_options.OmitRawHtml)
        {
            _ = buffer.Append(text, i, close - i + 1);
        }

        return close + 1;
    }

    /// <summary>The emphasis an inline has.</summary>
    /// <param name="Bold">Whether it is strong.</param>
    /// <param name="Italic">Whether it is emphasised.</param>
    /// <param name="Strike">Whether it is struck through.</param>
    /// <param name="Code">Whether it is code.</param>
    private readonly record struct InlineFormat(bool Bold, bool Italic, bool Strike, bool Code);

    /// <summary>Where inlines go while they are parsed, and the line being parsed.</summary>
    /// <param name="Output">The inlines.</param>
    /// <param name="Line">The line.</param>
    private record struct InlineState(List<PdfInline> Output, int Line)
    {
        /// <summary>Gets a value indicating whether the text is a link's label.</summary>
        internal bool InLink { get; init; }
    }
}
