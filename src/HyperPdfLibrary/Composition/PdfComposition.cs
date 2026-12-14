// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Composition;

/// <summary>A document described by its content and styles: sections of paragraphs, lists, tables and more. <see cref="PdfComposer"/> lays it out on pages.</summary>
/// <param name="Styles">The named styles that paragraphs and runs use.</param>
/// <param name="Sections">The sections, in order.</param>
[DebuggerDisplay("PdfComposition: {Sections.Count} sections")]
public sealed record PdfComposition(PdfStyleSheet Styles, IReadOnlyList<PdfSection> Sections)
{
    /// <summary>The default most marks in one tab leader, enough to fill the widest page a PDF viewer shows.</summary>
    private const int DefaultMaximumLeaderMarks = 10_000;

    /// <summary>
    /// Gets the most dots or dashes drawn in one tab leader; the default is 10,000. A tab on an enormously wide page, or in tiny
    /// type, would otherwise ask for more marks than memory holds.
    /// </summary>
    public int MaximumLeaderMarks { get; init; } = DefaultMaximumLeaderMarks;

    /// <summary>Gets the document's title, which the <see cref="PdfFieldKind.Title"/> field shows.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the document's author, which the <see cref="PdfFieldKind.Author"/> field shows.</summary>
    public string? Author { get; init; }

    /// <summary>Gets the layers that blocks can be drawn in, in the order a reader lists them; empty for none.</summary>
    public IReadOnlyList<PdfLayerDefinition> Layers { get; init; } = [];

    /// <summary>
    /// Gets the names of the levels of the document part hierarchy, top level first, such as Batch and Recipient, for sections
    /// that set <see cref="PdfSection.DocumentPart"/>; empty names the levels Level1, Level2 and so on.
    /// </summary>
    public IReadOnlyList<string> DocumentPartLevels { get; init; } = [];

    /// <summary>Gets the level, counted from 1, whose parts are the records of a variable-data document, or zero to use the deepest level.</summary>
    public int DocumentPartRecordLevel { get; init; }

    /// <summary>Gets the files associated with the whole document, such as the data a report was made from.</summary>
    public IReadOnlyList<PdfAttachmentSpec> AssociatedFiles { get; init; } = [];

    /// <summary>Gets the title of the list endnotes are gathered into at the end of the document when no <see cref="PdfEndnoteList"/> shows them, or <see langword="null"/> for no title.</summary>
    public string? EndnotesTitle { get; init; }
}
