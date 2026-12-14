// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>The text of one block, or of a paragraph that runs over a page end, with where each part came from.</summary>
[DebuggerDisplay("ChunkUnit: {Text.Length} characters")]
internal sealed class ChunkUnit
{
    /// <summary>The characters that end a sentence, after which a paragraph is not continued on the next page.</summary>
    private const string SentenceEnds = ".!?:;";

    /// <summary>Initializes a new instance of the <see cref="ChunkUnit"/> class.</summary>
    /// <param name="block">The block.</param>
    /// <param name="pageIndex">The page it is on.</param>
    internal ChunkUnit(PdfSemanticNode block, int pageIndex)
    {
        IsParagraph = block.Role == PdfSemanticRole.Paragraph;
        Left = block.Bounds.Left;
        Text = block.Role == PdfSemanticRole.Table ? TableText(block) : BlockText(block, Links);
        Citations.Add(new(0, Text.Length, pageIndex, block.Bounds, block.Origin));
    }

    /// <summary>Initializes a new instance of the <see cref="ChunkUnit"/> class with text and citations already made.</summary>
    /// <param name="text">The text.</param>
    /// <param name="citations">The citations.</param>
    /// <param name="links">The links.</param>
    internal ChunkUnit(string text, List<PdfChunkCitation> citations, List<PdfChunkLink> links)
    {
        Text = text;
        Citations = citations;
        Links = links;
    }

    /// <summary>Gets the text.</summary>
    internal string Text { get; private set; }

    /// <summary>Gets where each part of the text came from, relative to the text.</summary>
    internal List<PdfChunkCitation> Citations { get; } = [];

    /// <summary>Gets the links.</summary>
    internal List<PdfChunkLink> Links { get; } = [];

    /// <summary>Gets a value indicating whether the block is a paragraph.</summary>
    internal bool IsParagraph { get; }

    /// <summary>Gets the block's left edge.</summary>
    internal float Left { get; }

    /// <summary>Gets a value indicating whether the text stops mid-sentence, so the paragraph may go on over the page end.</summary>
    internal bool EndsMidSentence
    {
        get
        {
            var trimmed = Text.AsSpan().TrimEnd();
            return !trimmed.IsEmpty && !SentenceEnds.Contains(trimmed[^1], StringComparison.Ordinal);
        }
    }

    /// <summary>Clips citations to a range of text and moves them to start at the range's start.</summary>
    /// <param name="citations">The citations.</param>
    /// <param name="from">The range's start.</param>
    /// <param name="to">The range's end.</param>
    /// <returns>The clipped citations.</returns>
    internal static List<PdfChunkCitation> Clip(List<PdfChunkCitation> citations, int from, int to)
    {
        var clipped = new List<PdfChunkCitation>();
        foreach (var citation in citations)
        {
            var start = Math.Max(citation.Start, from);
            var end = Math.Min(citation.Start + citation.Length, to);
            if (end > start)
            {
                clipped.Add(citation with { Start = start - from, Length = end - start });
            }
        }

        return clipped;
    }

    /// <summary>Adds a paragraph that goes on from this one on the next page, joined with a space.</summary>
    /// <param name="next">The paragraph's next part.</param>
    internal void Continue(ChunkUnit next)
    {
        var offset = Text.Length + 1;
        Text = $"{Text} {next.Text}";
        foreach (var citation in next.Citations)
        {
            Citations.Add(citation with { Start = citation.Start + offset });
        }

        Links.AddRange(next.Links);
    }

    /// <summary>Gets a block's text and links.</summary>
    /// <param name="block">The block.</param>
    /// <param name="links">Receives the links.</param>
    /// <returns>The text.</returns>
    private static string BlockText(PdfSemanticNode block, List<PdfChunkLink> links)
    {
        var text = new StringBuilder();
        foreach (var piece in SemanticInline.Read(block))
        {
            _ = text.Append(piece.Text);
            if (piece.Uri is { } uri)
            {
                links.Add(new(piece.Text.Trim(), uri));
            }
        }

        return text.ToString().Trim();
    }

    /// <summary>Gets a table's text: cells separated by tabs and rows by line ends.</summary>
    /// <param name="block">The table.</param>
    /// <returns>The text.</returns>
    private static string TableText(PdfSemanticNode block)
    {
        var table = new SemanticTable(block);
        var text = new StringBuilder();
        foreach (var row in table.Rows)
        {
            _ = text.Length > 0 ? text.Append('\n') : text;
            _ = text.AppendJoin('\t', row.ConvertAll(TableFragment.CellText));
        }

        return text.ToString();
    }
}
