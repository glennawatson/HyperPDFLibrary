// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>The page size, margins and type of a flowed document.</summary>
/// <param name="BodyFont">The font of paragraphs and, unless <see cref="HeadingFont"/> is set, of headings.</param>
[DebuggerDisplay("PdfFlowOptions: {PageWidth} x {PageHeight}, body {BodySize} pt")]
public sealed record PdfFlowOptions(PdfCanvasFont BodyFont)
{
    /// <summary>Gets the page width in points; the default is A4.</summary>
    public float PageWidth { get; init; } = 595.28F;

    /// <summary>Gets the page height in points; the default is A4.</summary>
    public float PageHeight { get; init; } = 841.89F;

    /// <summary>Gets the margin on every side in points.</summary>
    public float Margin { get; init; } = 72F;

    /// <summary>Gets the size of body text in points.</summary>
    public float BodySize { get; init; } = 11F;

    /// <summary>Gets the line pitch as a multiple of the font size.</summary>
    public float LineSpacing { get; init; } = 1.4F;

    /// <summary>Gets the font of headings, or <see langword="null"/> to use <see cref="BodyFont"/>.</summary>
    public PdfCanvasFont? HeadingFont { get; init; }

    /// <summary>Gets the colour of paragraphs and page numbers; the default is black.</summary>
    public PdfRgbColor BodyColor { get; init; } = PdfRgbColor.Black;

    /// <summary>Gets the colour of headings, or null to use the body colour.</summary>
    public PdfRgbColor? HeadingColor { get; init; }

    /// <summary>Gets how lines of a paragraph align within the page margins.</summary>
    public PdfTableAlignment BodyAlignment { get; init; }

    /// <summary>Gets how lines of a heading align within the page margins.</summary>
    public PdfTableAlignment HeadingAlignment { get; init; }

    /// <summary>
    /// Gets the ordered fallback fonts inherited by body paragraphs, headings, tables, cells, rich text runs, and code blocks
    /// when not overridden at a narrower scope.
    /// </summary>
    public IReadOnlyList<PdfCanvasFont>? FallbackFonts { get; init; }

    /// <summary>Gets a value indicating whether each page gets its number at the bottom, as a pagination artifact.</summary>
    public bool PageNumbers { get; init; }

    /// <summary>Gets how the page number lines up between the left and right page margins; the default is <see cref="PdfTableAlignment.Center"/>.</summary>
    public PdfTableAlignment PageNumberAlignment { get; init; } = PdfTableAlignment.Center;

    /// <summary>Gets the distance in points from the bottom of the page to the page number's baseline, or <see langword="null"/> to place it halfway up the bottom margin.</summary>
    public float? PageNumberOffset { get; init; }

    /// <summary>Gets text placed immediately before the page number when <see cref="PageNumbers"/> is <see langword="true"/>.</summary>
    public string PageNumberPrefix { get; init; } = string.Empty;

    /// <summary>Gets text placed immediately after the page number when <see cref="PageNumbers"/> is <see langword="true"/>.</summary>
    public string PageNumberSuffix { get; init; } = string.Empty;

    /// <summary>Gets the header, footer, background and watermark repeated on every page, or <see langword="null"/> for none.</summary>
    public PdfPageTemplate? PageTemplate { get; init; }

    /// <summary>Gets a value indicating whether each heading adds an entry to the document outline (bookmarks), nested by its level.</summary>
    public bool Outline { get; init; }

    /// <summary>Gets the top of the body on every page: below the top margin and the tallest header.</summary>
    internal float ContentTop => PageHeight - Margin - (PageTemplate?.HeaderReserve ?? 0F);

    /// <summary>Gets the bottom of the body on every page: above the bottom margin and the tallest footer.</summary>
    internal float ContentBottom => Margin + (PageTemplate?.FooterReserve ?? 0F);
}
