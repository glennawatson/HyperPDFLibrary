// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// A line of text in a header or footer. The text can hold page fields, which are filled in when the document is
/// finished, so the totals count every page: <c>{page}</c> is the page number, <c>{pages}</c> the number of pages in the
/// document, <c>{section-page}</c> the page within this flow and <c>{section-pages}</c> the number of pages in this flow.
/// </summary>
/// <param name="Text">The text. A line break (<c>\n</c>, <c>\r\n</c> or <c>\r</c>) starts a new line; the lines are stacked and centred in the band as one block.</param>
[DebuggerDisplay("PdfPageBandText: {Text}")]
public sealed record PdfPageBandText(string Text) : PdfPageBandItem
{
    /// <summary>Gets the field replaced by the page number.</summary>
    public static string PageField => "{page}";

    /// <summary>Gets the field replaced by the number of pages in the document.</summary>
    public static string PagesField => "{pages}";

    /// <summary>Gets the field replaced by the page number within the flow, counted from 1.</summary>
    public static string SectionPageField => "{section-page}";

    /// <summary>Gets the field replaced by the number of pages in the flow.</summary>
    public static string SectionPagesField => "{section-pages}";

    /// <summary>Gets the font, or <see langword="null"/> for the flow's body font.</summary>
    public PdfCanvasFont? Font { get; init; }

    /// <summary>Gets the font size in points, or <see langword="null"/> for nine tenths of the flow's body size.</summary>
    public float? FontSize { get; init; }

    /// <summary>Gets the text colour, or <see langword="null"/> for the flow's body colour.</summary>
    public PdfRgbColor? Color { get; init; }
}
