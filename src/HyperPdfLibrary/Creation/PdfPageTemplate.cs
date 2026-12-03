// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// What every page of a flow gets without drawing it page by page: a header, a footer, a background and a watermark.
/// Set it as <see cref="PdfFlowOptions.PageTemplate"/>. Each page is painted in this order: background, a watermark placed
/// <see cref="PdfWatermarkPlacement.Behind"/>, the flowed content, the header and footer, then a watermark placed
/// <see cref="PdfWatermarkPlacement.InFront"/>. The body is the same size on every page: it is shortened by the tallest
/// header and the tallest footer this template can use.
/// </summary>
[DebuggerDisplay("PdfPageTemplate: header {Header != null}, footer {Footer != null}")]
public sealed record PdfPageTemplate
{
    /// <summary>Gets the header of pages that have no more specific one, or <see langword="null"/> for none.</summary>
    public PdfPageBand? Header { get; init; }

    /// <summary>Gets the footer of pages that have no more specific one, or <see langword="null"/> for none.</summary>
    public PdfPageBand? Footer { get; init; }

    /// <summary>Gets a value indicating whether the first page of the flow uses <see cref="FirstPageHeader"/>, <see cref="FirstPageFooter"/> and <see cref="FirstPageBackground"/>.</summary>
    public bool DifferentFirstPage { get; init; }

    /// <summary>Gets the header of the first page when <see cref="DifferentFirstPage"/> is set, or <see langword="null"/> for none.</summary>
    public PdfPageBand? FirstPageHeader { get; init; }

    /// <summary>Gets the footer of the first page when <see cref="DifferentFirstPage"/> is set, or <see langword="null"/> for none.</summary>
    public PdfPageBand? FirstPageFooter { get; init; }

    /// <summary>Gets a value indicating whether even pages use <see cref="EvenPageHeader"/> and <see cref="EvenPageFooter"/>.</summary>
    public bool DifferentOddAndEven { get; init; }

    /// <summary>Gets the header of even pages when <see cref="DifferentOddAndEven"/> is set, or <see langword="null"/> for none.</summary>
    public PdfPageBand? EvenPageHeader { get; init; }

    /// <summary>Gets the footer of even pages when <see cref="DifferentOddAndEven"/> is set, or <see langword="null"/> for none.</summary>
    public PdfPageBand? EvenPageFooter { get; init; }

    /// <summary>Gets the background of pages that have no more specific one, or <see langword="null"/> for none.</summary>
    public PdfPageBackground? Background { get; init; }

    /// <summary>Gets the background of the first page when <see cref="DifferentFirstPage"/> is set, or <see langword="null"/> for none.</summary>
    public PdfPageBackground? FirstPageBackground { get; init; }

    /// <summary>Gets the watermark, or <see langword="null"/> for none; <see cref="PdfWatermark.Pages"/> picks the pages.</summary>
    public PdfWatermark? Watermark { get; init; }

    /// <summary>
    /// Gets the number <c>{page}</c> shows on the flow's first page, or <see langword="null"/> to number pages by their place in
    /// the document. A later flow can restart its numbering with this.
    /// </summary>
    public int? FirstPageNumber { get; init; }

    /// <summary>Gets the space the tallest header takes from the top of the body.</summary>
    internal float HeaderReserve => Math.Max(Reserve(Header), Math.Max(DifferentFirstPage ? Reserve(FirstPageHeader) : 0F, DifferentOddAndEven ? Reserve(EvenPageHeader) : 0F));

    /// <summary>Gets the space the tallest footer takes from the bottom of the body.</summary>
    internal float FooterReserve => Math.Max(Reserve(Footer), Math.Max(DifferentFirstPage ? Reserve(FirstPageFooter) : 0F, DifferentOddAndEven ? Reserve(EvenPageFooter) : 0F));

    /// <summary>Checks every part of the template.</summary>
    /// <exception cref="ArgumentException">A part is not valid.</exception>
    internal void Validate()
    {
        Header?.Validate();
        Footer?.Validate();
        FirstPageHeader?.Validate();
        FirstPageFooter?.Validate();
        EvenPageHeader?.Validate();
        EvenPageFooter?.Validate();
        Background?.Validate();
        FirstPageBackground?.Validate();
        Watermark?.Validate();
    }

    /// <summary>Picks the header of a page.</summary>
    /// <param name="sectionPage">The page's index within the flow, from 0.</param>
    /// <param name="documentPage">The page's number in the document, from 1.</param>
    /// <returns>The band, or <see langword="null"/> for none.</returns>
    internal PdfPageBand? GetHeader(int sectionPage, int documentPage)
    {
        if (DifferentFirstPage && sectionPage == 0)
        {
            return FirstPageHeader;
        }

        return DifferentOddAndEven && IsEven(documentPage) ? EvenPageHeader : Header;
    }

    /// <summary>Picks the footer of a page.</summary>
    /// <param name="sectionPage">The page's index within the flow, from 0.</param>
    /// <param name="documentPage">The page's number in the document, from 1.</param>
    /// <returns>The band, or <see langword="null"/> for none.</returns>
    internal PdfPageBand? GetFooter(int sectionPage, int documentPage)
    {
        if (DifferentFirstPage && sectionPage == 0)
        {
            return FirstPageFooter;
        }

        return DifferentOddAndEven && IsEven(documentPage) ? EvenPageFooter : Footer;
    }

    /// <summary>Picks the background of a page.</summary>
    /// <param name="sectionPage">The page's index within the flow, from 0.</param>
    /// <returns>The background, or <see langword="null"/> for none.</returns>
    internal PdfPageBackground? GetBackground(int sectionPage) => DifferentFirstPage && sectionPage == 0 ? FirstPageBackground : Background;

    /// <summary>Gets the watermark of a page.</summary>
    /// <param name="sectionPage">The page's index within the flow, from 0.</param>
    /// <param name="documentPage">The page's number in the document, from 1.</param>
    /// <param name="placement">The placement being painted.</param>
    /// <returns>The watermark, or <see langword="null"/> when the page has none in that placement.</returns>
    internal PdfWatermark? GetWatermark(int sectionPage, int documentPage, PdfWatermarkPlacement placement) =>
        Watermark is { } watermark && watermark.Placement == placement && IsSelected(watermark.Pages, sectionPage, documentPage) ? watermark : null;

    /// <summary>Determines whether a page is in a selection.</summary>
    /// <param name="selection">The selection.</param>
    /// <param name="sectionPage">The page's index within the flow, from 0.</param>
    /// <param name="documentPage">The page's number in the document, from 1.</param>
    /// <returns><see langword="true"/> when the page is selected.</returns>
    private static bool IsSelected(PdfPageSelection selection, int sectionPage, int documentPage) => selection switch
    {
        PdfPageSelection.First => sectionPage == 0,
        PdfPageSelection.AllButFirst => sectionPage > 0,
        PdfPageSelection.Odd => !IsEven(documentPage),
        PdfPageSelection.Even => IsEven(documentPage),
        _ => true,
    };

    /// <summary>Determines whether a page number is even.</summary>
    /// <param name="documentPage">The page's number in the document, from 1.</param>
    /// <returns><see langword="true"/> for pages 2, 4, 6 and so on.</returns>
    private static bool IsEven(int documentPage) => (documentPage & 1) == 0;

    /// <summary>Gets the space a band takes.</summary>
    /// <param name="band">The band, or <see langword="null"/>.</param>
    /// <returns>The space in points.</returns>
    private static float Reserve(PdfPageBand? band) => band?.Reserve ?? 0F;
}
