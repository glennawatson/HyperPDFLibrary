// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Export;

/// <summary>A piece of a document's text for indexing, with its section and where every part of it came from.</summary>
/// <param name="Index">The chunk's place in the document, counted from 0.</param>
/// <param name="Text">The text; blocks are separated by a blank line, table cells by tabs and rows by line ends.</param>
/// <param name="Headings">The headings the chunk is under, outermost first.</param>
/// <param name="Citations">Where each part of the text came from, in text order.</param>
/// <param name="Links">The links in the chunk.</param>
[DebuggerDisplay("PdfTextChunk {Index}: {Text.Length} characters")]
public sealed record PdfTextChunk(int Index, string Text, IReadOnlyList<string> Headings, IReadOnlyList<PdfChunkCitation> Citations, IReadOnlyList<PdfChunkLink> Links)
{
    /// <summary>Gets the zero based page the chunk starts on, or -1 for a chunk with no citations.</summary>
    public int FirstPage => Citations.Count == 0 ? -1 : Citations[0].PageIndex;

    /// <summary>Gets the zero based page the chunk ends on, or -1 for a chunk with no citations.</summary>
    public int LastPage => Citations.Count == 0 ? -1 : Citations[^1].PageIndex;
}
