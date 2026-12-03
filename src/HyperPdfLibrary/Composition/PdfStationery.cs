// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Pages of other documents drawn behind or in front of a section's pages, such as a letterhead or a preprinted form, kept as
/// vector forms made by <see cref="PdfDocumentCreator.ImportPageAsForm"/>. Each form is stored once however many pages show
/// it. Stationery is decoration: in a tagged document it is a pagination artifact, outside the reading order, and the body
/// drawn over it stays selectable and tagged. Annotations and links of the source pages are not copied.
/// </summary>
[DebuggerDisplay("PdfStationery: {Fit}")]
public sealed record PdfStationery
{
    /// <summary>Gets the page drawn behind pages that have no more specific one, or <see langword="null"/> for none.</summary>
    public PdfImportedPage? Background { get; init; }

    /// <summary>Gets the page drawn behind the section's first page, or <see langword="null"/> to use <see cref="Background"/>.</summary>
    public PdfImportedPage? FirstPageBackground { get; init; }

    /// <summary>Gets the page drawn behind even pages, or <see langword="null"/> to use <see cref="Background"/>.</summary>
    public PdfImportedPage? EvenPageBackground { get; init; }

    /// <summary>Gets the page drawn in front of every page of the section, such as a stamp, or <see langword="null"/> for none.</summary>
    public PdfImportedPage? Foreground { get; init; }

    /// <summary>Gets how a stationery page is sized to the page it is drawn on.</summary>
    public PdfStationeryFit Fit { get; init; }

    /// <summary>Makes stationery with one background for every page.</summary>
    /// <param name="background">The page drawn behind every page.</param>
    /// <returns>The stationery.</returns>
    public static PdfStationery Behind(PdfImportedPage background) => new() { Background = background };

    /// <summary>Picks the background of a page.</summary>
    /// <param name="sectionPage">The page's place in its section, counted from 1.</param>
    /// <param name="documentPage">The page's place in the document, counted from 1.</param>
    /// <returns>The background, or <see langword="null"/> for none.</returns>
    internal PdfImportedPage? GetBackground(int sectionPage, int documentPage)
    {
        if (sectionPage == 1 && FirstPageBackground is { } first)
        {
            return first;
        }

        return (documentPage & 1) == 0 && EvenPageBackground is { } even ? even : Background;
    }
}
