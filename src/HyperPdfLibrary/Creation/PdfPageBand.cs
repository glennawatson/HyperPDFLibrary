// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// A header or footer repeated on the pages of a flow. A header sits at the top of the space inside the page margins and a
/// footer at the bottom; the flow's body starts below the header and ends above the footer, so the two never overlap.
/// </summary>
/// <param name="Items">The text and images, placed by their alignment.</param>
[DebuggerDisplay("PdfPageBand: {Items.Count} items, {Height} pt")]
public sealed record PdfPageBand(IReadOnlyList<PdfPageBandItem> Items)
{
    /// <summary>The default band height in points.</summary>
    private const float DefaultHeight = 24F;

    /// <summary>The default gap between the band and the body in points.</summary>
    private const float DefaultSpacing = 12F;

    /// <summary>Gets the height of the band in points; items are centred in it.</summary>
    public float Height { get; init; } = DefaultHeight;

    /// <summary>Gets the gap in points between the band and the body; a rule is drawn in the middle of it.</summary>
    public float Spacing { get; init; } = DefaultSpacing;

    /// <summary>Gets the line drawn across the margins between the band and the body, or <see langword="null"/> for none.</summary>
    public PdfStroke? Rule { get; init; }

    /// <summary>
    /// Gets the colour that fills the band from the left edge of the page to the right edge, whatever the margins, or
    /// <see langword="null"/> for none. It is painted under the band's items.
    /// </summary>
    public PdfRgbColor? Background { get; init; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Background"/> also covers the margin outside the band, reaching the top
    /// edge of the page for a header and the bottom edge for a footer.
    /// </summary>
    public bool BackgroundToEdge { get; init; }

    /// <summary>
    /// Gets the distance in points from each side of the page to the band's items, or <see langword="null"/> to line them up
    /// with the page margins. A smaller inset places items inside a full-width <see cref="Background"/>.
    /// </summary>
    public float? Inset { get; init; }

    /// <summary>Gets the space in points the band takes from the body: its height and spacing.</summary>
    internal float Reserve => Height + Spacing;

    /// <summary>Makes a band from text and image items.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The band.</returns>
    public static PdfPageBand Of(params PdfPageBandItem[] items) => new(items);

    /// <summary>Checks the band's sizes, colours and items.</summary>
    /// <exception cref="ArgumentNullException">The item list, an item or a text is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is negative, zero where it must be positive, or not finite, or a colour level is outside 0 to 1.</exception>
    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Items);
        ThrowIfNotPositive(Height, nameof(Height));
        ThrowIfNegativeOrNotFinite(Spacing, nameof(Spacing));
        if (Rule is { } rule)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(rule.Width, nameof(Rule));
        }

        Background?.Validate();
        if (Inset is { } inset)
        {
            ThrowIfNegativeOrNotFinite(inset, nameof(Inset));
        }

        foreach (var item in Items)
        {
            ArgumentNullException.ThrowIfNull(item, nameof(Items));
            if (item is PdfPageBandText text)
            {
                ValidateText(text);
            }
            else if (item is PdfPageBandImage { Height: { } height })
            {
                ThrowIfNotPositive(height, nameof(Items));
            }
        }
    }

    /// <summary>Checks a text item.</summary>
    /// <param name="text">The item.</param>
    /// <exception cref="ArgumentNullException">The text is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not a finite positive number, or a colour level is outside 0 to 1.</exception>
    private static void ValidateText(PdfPageBandText text)
    {
        ArgumentNullException.ThrowIfNull(text.Text, nameof(Items));
        if (text.FontSize is { } size)
        {
            ThrowIfNotPositive(size, nameof(Items));
        }

        text.Color?.Validate();
    }

    /// <summary>Throws when a size is not a finite positive number.</summary>
    /// <param name="value">The size.</param>
    /// <param name="name">The name of the property.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is NaN, infinite, zero or negative.</exception>
    private static void ThrowIfNotPositive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0F)
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be a finite positive number.");
        }
    }

    /// <summary>Throws when a size is not a finite non-negative number.</summary>
    /// <param name="value">The size.</param>
    /// <param name="name">The name of the property.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is NaN, infinite or negative.</exception>
    private static void ThrowIfNegativeOrNotFinite(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0F)
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be a finite non-negative number.");
        }
    }
}
