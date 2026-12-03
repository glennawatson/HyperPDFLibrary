// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A numbered caption, such as "Figure 2: Revenue by region", and optionally the figure, table or equation it captions, which is
/// kept on the same page. The number counts captions of the same kind in the document, or in the section. Give the caption an
/// <see cref="PdfBlock.Id"/> to refer to it with a <see cref="PdfCrossReference"/>, from before or after it. In a tagged document
/// the caption is a <c>Caption</c> element and it and its content share a grouping element.
/// </summary>
/// <param name="Kind">The kind of caption, which starts its text and has its own numbers, such as Figure, Table or Equation.</param>
/// <param name="Inlines">The caption's text after its number.</param>
[DebuggerDisplay("PdfCaption: {Kind}")]
public sealed record PdfCaption(string Kind, IReadOnlyList<PdfInline> Inlines) : PdfBlock
{
    /// <summary>Gets the figure, table or other block the caption belongs to, or <see langword="null"/> for a caption on its own.</summary>
    public PdfBlock? Content { get; init; }

    /// <summary>Gets whether the caption is above or below its content.</summary>
    public PdfCaptionPosition Position { get; init; }

    /// <summary>Gets a value indicating whether the numbers start again in each section.</summary>
    public bool NumberBySection { get; init; }

    /// <summary>Gets how the number is written.</summary>
    public PdfNumberFormat NumberFormat { get; init; }

    /// <summary>Gets the text between the number and the caption's text.</summary>
    public string Separator { get; init; } = ": ";

    /// <summary>Gets the paragraph style of the caption; the default is <see cref="PdfStyleNames.Caption"/>.</summary>
    public string? Style { get; init; }

    /// <summary>Makes a caption for a figure, below it.</summary>
    /// <param name="content">The figure.</param>
    /// <param name="text">The caption's text.</param>
    /// <returns>The caption.</returns>
    public static PdfCaption Figure(PdfBlock content, string text) => new("Figure", [new PdfRun(text)]) { Content = content, Position = PdfCaptionPosition.Below };

    /// <summary>Makes a caption for a table, above it.</summary>
    /// <param name="content">The table.</param>
    /// <param name="text">The caption's text.</param>
    /// <returns>The caption.</returns>
    public static PdfCaption Table(PdfBlock content, string text) => new("Table", [new PdfRun(text)]) { Content = content, Position = PdfCaptionPosition.Above };
}
