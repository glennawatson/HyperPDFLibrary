// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// A short label, such as <c>PASS</c> or <c>FAIL</c>, drawn in a filled box after the last line of a
/// <see cref="PdfFlowHeading"/>. Its text is part of the heading's text in a tagged document; the box is decoration.
/// </summary>
/// <param name="Text">The label, on one line.</param>
/// <param name="Background">The colour that fills the box.</param>
[DebuggerDisplay("PdfFlowBadge: {Text}")]
public sealed record PdfFlowBadge(string Text, PdfRgbColor Background)
{
    /// <summary>Gets the colour of the label; the default is white.</summary>
    public PdfRgbColor Color { get; init; } = PdfRgbColor.White;

    /// <summary>Gets the font of the label, or <see langword="null"/> for the heading's font.</summary>
    public PdfCanvasFont? Font { get; init; }

    /// <summary>Gets the size of the label in points, or <see langword="null"/> for three quarters of the heading's size.</summary>
    public float? FontSize { get; init; }

    /// <summary>Checks the label, colours and size.</summary>
    /// <exception cref="ArgumentNullException">The label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The label has a line break.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not a finite positive number, or a colour level is outside 0 to 1.</exception>
    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Text);
        if (Text.AsSpan().IndexOfAny('\r', '\n') >= 0)
        {
            throw new ArgumentException("A badge label must be on one line.", nameof(Text));
        }

        Background.Validate();
        Color.Validate();
        if (FontSize is { } size && (!float.IsFinite(size) || size <= 0F))
        {
            throw new ArgumentOutOfRangeException(nameof(FontSize), size, "The size must be a finite positive number.");
        }
    }
}
