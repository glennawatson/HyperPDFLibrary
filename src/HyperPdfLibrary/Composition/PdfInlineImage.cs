// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// An image in the text of a paragraph, such as an icon, that wraps with the words next to it as one unit. With alternative
/// text it is a <c>Figure</c> in a tagged document; without, it is decoration. Its actual text, when set, is what text
/// extraction and search see in its place.
/// </summary>
/// <param name="Image">The image.</param>
/// <param name="Width">The width in points.</param>
/// <param name="Height">The height in points.</param>
[DebuggerDisplay("PdfInlineImage: {Width} x {Height}")]
public sealed record PdfInlineImage(PdfCreatedImage Image, float Width, float Height) : PdfInline
{
    /// <summary>Gets how the image sits against the text.</summary>
    public PdfInlineAlignment Alignment { get; init; }

    /// <summary>Gets how far the image is raised from where its alignment puts it, in points; negative lowers it.</summary>
    public float BaselineOffset { get; init; }

    /// <summary>Gets what the image shows, for people who cannot see it; <see langword="null"/> marks it as decoration.</summary>
    public string? AlternativeText { get; init; }

    /// <summary>Gets the text the image stands for, such as a symbol it draws, or <see langword="null"/> for none.</summary>
    public string? ActualText { get; init; }
}
