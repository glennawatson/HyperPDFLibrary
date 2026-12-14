// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace HyperPdfLibrary.Export;

/// <summary>Packs block texts into chunks of a bounded size, with overlap inside a section and a break at each heading.</summary>
[DebuggerDisplay("ChunkBuilder: chunk {_index}")]
internal sealed class ChunkBuilder
{
    /// <summary>The separator between blocks in a chunk.</summary>
    private const string BlockSeparator = "\n\n";

    /// <summary>The options.</summary>
    private readonly PdfChunkOptions _options;

    /// <summary>The text of the chunk being built.</summary>
    private readonly StringBuilder _text = new();

    /// <summary>The citations of the chunk being built.</summary>
    private readonly List<PdfChunkCitation> _citations = [];

    /// <summary>The links of the chunk being built.</summary>
    private readonly List<PdfChunkLink> _links = [];

    /// <summary>The headings over the current place, outermost first.</summary>
    private readonly List<Heading> _headings = [];

    /// <summary>The chunks made and not yet taken.</summary>
    private readonly List<PdfTextChunk> _ready = [];

    /// <summary>The headings over the chunk being built.</summary>
    private string[] _chunkHeadings = [];

    /// <summary>How many characters the chunk being built has beyond the overlap it started with.</summary>
    private int _fresh;

    /// <summary>The next chunk's index.</summary>
    private int _index;

    /// <summary>Initializes a new instance of the <see cref="ChunkBuilder"/> class.</summary>
    /// <param name="options">The options.</param>
    internal ChunkBuilder(PdfChunkOptions options) => _options = options;

    /// <summary>Adds a block's text, split between words when it is longer than a chunk.</summary>
    /// <param name="unit">The text.</param>
    internal void Add(ChunkUnit unit)
    {
        var text = unit.Text;
        var start = 0;
        while (start < text.Length)
        {
            var separator = start == 0 && _text.Length > 0 ? BlockSeparator : string.Empty;
            if (text.Length - start > _options.MaximumCharacters - _text.Length - separator.Length && _fresh > 0)
            {
                Flush(true);
                separator = start == 0 && _text.Length > 0 ? BlockSeparator : string.Empty;
            }

            var room = _options.MaximumCharacters - _text.Length - separator.Length;
            if (room <= 0)
            {
                // Tiny chunks cannot always hold the overlap, a block separator and a new character.
                Reset(string.Empty, [], []);
                separator = string.Empty;
                room = _options.MaximumCharacters;
            }

            var end = FindCut(text, start, room);
            var piece = text[start..end];
            var links = unit.Links.FindAll(l => piece.Contains(l.Text, StringComparison.Ordinal));
            _ = _text.Append(separator);
            AddPiece(new(piece, ChunkUnit.Clip(unit.Citations, start, end), links));
            start = end;
        }
    }

    /// <summary>Starts a section under a heading.</summary>
    /// <param name="level">The heading's level, from 1.</param>
    /// <param name="text">The heading's text.</param>
    internal void StartSection(int level, string text)
    {
        if (_options.BreakAtHeadings)
        {
            Flush(false);
        }

        while (_headings.Count > 0 && _headings[^1].Level >= level)
        {
            _headings.RemoveAt(_headings.Count - 1);
        }

        _headings.Add(new(level, text));
        if (_fresh == 0)
        {
            _chunkHeadings = HeadingTexts();
        }
    }

    /// <summary>Finishes the chunk being built.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Finish() => Flush(false);

    /// <summary>Takes the chunks made so far.</summary>
    /// <returns>The chunks.</returns>
    internal List<PdfTextChunk> Take()
    {
        var chunks = new List<PdfTextChunk>(_ready);
        _ready.Clear();
        return chunks;
    }

    /// <summary>Finds where to end a piece of text: the end, else the last space before the size limit, else the limit.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The piece's start.</param>
    /// <param name="maximum">The most characters a piece has.</param>
    /// <returns>The piece's end.</returns>
    private static int FindCut(string text, int start, int maximum)
    {
        if (text.Length - start <= maximum)
        {
            return text.Length;
        }

        var space = text.LastIndexOf(' ', start + maximum - 1, maximum);
        return space > start ? space + 1 : start + maximum;
    }

    /// <summary>Appends text that fits the current chunk, translating its citation offsets.</summary>
    /// <param name="piece">The text.</param>
    private void AddPiece(ChunkUnit piece)
    {
        var offset = _text.Length;
        _ = _text.Append(piece.Text);
        foreach (var citation in piece.Citations)
        {
            _citations.Add(citation with { Start = citation.Start + offset });
        }

        _links.AddRange(piece.Links);
        _fresh += piece.Text.Length;
    }

    /// <summary>Makes a chunk of what has been gathered, when it has anything new.</summary>
    /// <param name="overlap">Whether the next chunk starts with the end of this one.</param>
    private void Flush(bool overlap)
    {
        if (_fresh == 0)
        {
            Reset(string.Empty, [], []);
            return;
        }

        var text = _text.ToString();
        _ready.Add(new(_index, text, _chunkHeadings, [.. _citations], [.. _links]));
        _index++;
        _chunkHeadings = HeadingTexts();
        if (!overlap || _options.OverlapCharacters <= 0)
        {
            Reset(string.Empty, [], []);
            return;
        }

        var from = Math.Max(0, text.Length - _options.OverlapCharacters);
        var space = text.IndexOf(' ', from);
        from = space >= 0 ? space + 1 : from;
        var tail = text[from..];
        Reset(tail, ChunkUnit.Clip(_citations, from, text.Length), _links.FindAll(l => tail.Contains(l.Text, StringComparison.Ordinal)));
    }

    /// <summary>Starts the next chunk with some text, or empty.</summary>
    /// <param name="text">The text it starts with.</param>
    /// <param name="citations">Its citations.</param>
    /// <param name="links">Its links.</param>
    private void Reset(string text, List<PdfChunkCitation> citations, List<PdfChunkLink> links)
    {
        _ = _text.Clear().Append(text);
        _citations.Clear();
        _citations.AddRange(citations);
        _links.Clear();
        _links.AddRange(links);
        _fresh = 0;
    }

    /// <summary>Snapshots the current hierarchy for the next chunk.</summary>
    /// <returns>The heading labels, outermost first.</returns>
    private string[] HeadingTexts()
    {
        var labels = new string[_headings.Count];
        for (var i = 0; i < labels.Length; i++)
        {
            labels[i] = _headings[i].Text;
        }

        return labels;
    }

    /// <summary>A heading can follow a shallower heading without all intermediate levels being present.</summary>
    /// <param name="Level">The heading's actual level.</param>
    /// <param name="Text">The heading label.</param>
    private readonly record struct Heading(int Level, string Text);
}
