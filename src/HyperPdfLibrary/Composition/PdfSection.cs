// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A section: content that shares one page setup, with its own headers and footers. A section starts on a new page.</summary>
/// <param name="Blocks">The section's content.</param>
[DebuggerDisplay("PdfSection: {Blocks.Count} blocks")]
public sealed record PdfSection(IReadOnlyList<PdfBlock> Blocks)
{
    /// <summary>Gets the paper, margins and numbering.</summary>
    public PdfPageSetup Setup { get; init; } = new();

    /// <summary>Gets the header of pages that have no more specific one, or <see langword="null"/> for none.</summary>
    public PdfRunningContent? Header { get; init; }

    /// <summary>Gets the footer of pages that have no more specific one, or <see langword="null"/> for none.</summary>
    public PdfRunningContent? Footer { get; init; }

    /// <summary>Gets the header of the first page when <see cref="PdfPageSetup.DifferentFirstPage"/> is set, or <see langword="null"/> for none.</summary>
    public PdfRunningContent? FirstPageHeader { get; init; }

    /// <summary>Gets the footer of the first page when <see cref="PdfPageSetup.DifferentFirstPage"/> is set, or <see langword="null"/> for none.</summary>
    public PdfRunningContent? FirstPageFooter { get; init; }

    /// <summary>Gets the header of even pages when <see cref="PdfPageSetup.DifferentOddAndEven"/> is set, or <see langword="null"/> to use <see cref="Header"/>.</summary>
    public PdfRunningContent? EvenPageHeader { get; init; }

    /// <summary>Gets the footer of even pages when <see cref="PdfPageSetup.DifferentOddAndEven"/> is set, or <see langword="null"/> to use <see cref="Footer"/>.</summary>
    public PdfRunningContent? EvenPageFooter { get; init; }

    /// <summary>Gets where the section starts; the default is a new page.</summary>
    public PdfSectionBreak Break { get; init; }

    /// <summary>Gets the columns the section's text flows through, or <see langword="null"/> for one column as wide as the text area.</summary>
    public PdfColumns? Columns { get; init; }

    /// <summary>
    /// Gets a value indicating whether a blank page added before the section by an odd or even page break shows the header and
    /// footer of the section before. The blank page belongs to the section before and is counted and numbered as one of its pages.
    /// </summary>
    public bool RunningContentOnBlankPages { get; init; }

    /// <summary>Gets a value indicating whether endnote numbers start again at 1 in this section.</summary>
    public bool RestartEndnotes { get; init; }

    /// <summary>Gets the stationery drawn behind or in front of the section's pages, such as a letterhead from another PDF, or <see langword="null"/> for none.</summary>
    public PdfStationery? Stationery { get; init; }

    /// <summary>Gets the document part (PDF 2.0 DPart) the section's pages belong to, or <see langword="null"/> for none.</summary>
    public PdfDocumentPartSpec? DocumentPart { get; init; }
}
