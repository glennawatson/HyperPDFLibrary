// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A table of contents built from the document's headings, or a list of figures or tables built from its captions. Each entry
/// shows the heading's or caption's text and the number its page shows, joined by a leader, and links to it. The entries come
/// from the finished layout, so they stay right when the contents themselves move later pages. In a tagged document the list is
/// a <c>TOC</c> element with a <c>TOCI</c> for each entry; the document outline is written separately and is not repeated as content.
/// </summary>
[DebuggerDisplay("PdfTableOfContents: {Title}")]
public sealed record PdfTableOfContents : PdfBlock
{
    /// <summary>The default indent of each level in points.</summary>
    private const float DefaultIndent = 14F;

    /// <summary>Gets the heading shown above the entries, or <see langword="null"/> for none. The heading is not itself an entry or in the outline.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the style of the title; the default is the first heading level's style.</summary>
    public string? TitleStyle { get; init; }

    /// <summary>Gets the highest heading level listed, counted from 1.</summary>
    public int MinimumLevel { get; init; } = 1;

    /// <summary>Gets the deepest heading level listed.</summary>
    public int MaximumLevel { get; init; } = 3;

    /// <summary>Gets the caption kind listed, such as Figure or Table, or <see langword="null"/> to list headings.</summary>
    public string? CaptionKind { get; init; }

    /// <summary>Gets the leader drawn between an entry's text and its page number.</summary>
    public PdfTabLeader Leader { get; init; } = PdfTabLeader.Dots;

    /// <summary>Gets how far each level is indented from the one above it, in points.</summary>
    public float LevelIndent { get; init; } = DefaultIndent;

    /// <summary>Gets a value indicating whether each entry shows its page number.</summary>
    public bool ShowPageNumbers { get; init; } = true;

    /// <summary>Gets a value indicating whether each entry links to its heading or caption.</summary>
    public bool Links { get; init; } = true;

    /// <summary>
    /// Gets the style of the entries, or <see langword="null"/> to use the style named <c>TOC 1</c>, <c>TOC 2</c> and so on for
    /// each level when the style sheet has it, and Normal otherwise.
    /// </summary>
    public string? EntryStyle { get; init; }

    /// <summary>Makes a table of contents of the first levels of headings.</summary>
    /// <param name="title">The title, or <see langword="null"/> for none.</param>
    /// <param name="maximumLevel">The deepest level listed.</param>
    /// <returns>The block.</returns>
    public static PdfTableOfContents ForHeadings(string? title, int maximumLevel) => new() { Title = title, MaximumLevel = maximumLevel };

    /// <summary>Makes a list of the captions of one kind, such as a list of figures.</summary>
    /// <param name="title">The title, or <see langword="null"/> for none.</param>
    /// <param name="kind">The caption kind, such as Figure.</param>
    /// <returns>The block.</returns>
    public static PdfTableOfContents ForCaptions(string? title, string kind) => new() { Title = title, CaptionKind = kind };
}
