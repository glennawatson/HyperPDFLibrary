// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>A heading's badge with its font and size resolved and its box measured.</summary>
/// <param name="Label">The badge.</param>
/// <param name="Font">The label's font.</param>
/// <param name="Size">The label's size in points.</param>
/// <param name="BoxWidth">The width of the filled box in points.</param>
[DebuggerDisplay("HeadingBadge: {Label.Text} {Size} pt")]
internal readonly record struct HeadingBadge(PdfFlowBadge Label, PdfCanvasFont Font, float Size, float BoxWidth)
{
    /// <summary>The default label size as a fraction of the heading's size.</summary>
    private const float SizeScale = 0.75F;

    /// <summary>The space between the label and the box's sides as a fraction of the label's size.</summary>
    private const float SidePaddingScale = 0.4F;

    /// <summary>The space between the label and the box's top and bottom as a fraction of the label's size.</summary>
    private const float EndPaddingScale = 0.2F;

    /// <summary>The gap between the heading's text and the box as a fraction of the label's size.</summary>
    private const float GapScale = 0.5F;

    /// <summary>The number of padded sides across or down the box.</summary>
    private const float PaddedSides = 2F;

    /// <summary>Gets the gap in points between the heading's text and the box.</summary>
    internal float Gap => Size * GapScale;

    /// <summary>Gets the width in points the badge takes from the heading's last line: the gap and the box.</summary>
    internal float Reserve => Gap + BoxWidth;

    /// <summary>Gets the space in points between the label and the box's left side.</summary>
    internal float SidePadding => Size * SidePaddingScale;

    /// <summary>Gets the height of the box in points.</summary>
    internal float BoxHeight => Font.GetAscent(Size) - Font.GetDescent(Size) + (Size * EndPaddingScale * PaddedSides);

    /// <summary>Resolves a heading's badge, checking it fits between the margins beside some heading text.</summary>
    /// <param name="label">The badge, or <see langword="null"/> for none.</param>
    /// <param name="headingFont">The heading's font, which the label inherits.</param>
    /// <param name="headingSize">The heading's size in points.</param>
    /// <param name="textWidth">The width between the page margins.</param>
    /// <returns>The resolved badge, or <see langword="null"/> when the heading has none.</returns>
    /// <exception cref="ArgumentException">The label is not valid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The badge is as wide as the space between the margins.</exception>
    internal static HeadingBadge? Create(PdfFlowBadge? label, PdfCanvasFont headingFont, float headingSize, float textWidth)
    {
        if (label is null)
        {
            return null;
        }

        label.Validate();
        var font = FontFallbackResolver.ResolveScopedFont(label.Font, null, headingFont);
        var size = label.FontSize ?? (headingSize * SizeScale);
        var badge = new HeadingBadge(label, font, size, font.Measure(label.Text, size) + (size * SidePaddingScale * PaddedSides));
        if (badge.Reserve >= textWidth)
        {
            throw new ArgumentOutOfRangeException(nameof(label), badge.Reserve, "The badge must leave room for heading text between the margins.");
        }

        return badge;
    }
}
