// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A vector graphic in the text of a paragraph, drawn by a component at a fixed size, such as a status dot or a small chart. It
/// wraps with the words next to it as one unit. The component's <see cref="IPdfComponent.Measure"/> is not called; its
/// <see cref="IPdfComponent.Draw"/> is given a canvas of this size.
/// </summary>
/// <param name="Component">The component that draws the graphic.</param>
/// <param name="Width">The width in points.</param>
/// <param name="Height">The height in points.</param>
[DebuggerDisplay("PdfInlineGraphic: {Width} x {Height}")]
public sealed record PdfInlineGraphic(IPdfComponent Component, float Width, float Height) : PdfInline
{
    /// <summary>Gets how the graphic sits against the text.</summary>
    public PdfInlineAlignment Alignment { get; init; }

    /// <summary>Gets how far the graphic is raised from where its alignment puts it, in points; negative lowers it.</summary>
    public float BaselineOffset { get; init; }

    /// <summary>Gets what the graphic shows, for people who cannot see it; <see langword="null"/> marks it as decoration.</summary>
    public string? AlternativeText { get; init; }

    /// <summary>Gets the text the graphic stands for, or <see langword="null"/> for none.</summary>
    public string? ActualText { get; init; }
}
