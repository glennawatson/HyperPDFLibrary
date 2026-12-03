// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// Text or an image painted across a page, such as DRAFT. It is centred on a point, turned and see-through, and is marked
/// as a watermark artifact (ISO 32000-2 14.8.2.2), so it takes no space in the flow and is not part of the tagged content.
/// Make one with <see cref="FromText(string)"/> or <see cref="FromImage(PdfCreatedImage)"/>.
/// </summary>
[DebuggerDisplay("PdfWatermark: {Text}")]
public sealed record PdfWatermark
{
    /// <summary>The default text size in points.</summary>
    private const float DefaultFontSize = 72F;

    /// <summary>The default angle in degrees.</summary>
    private const float DefaultAngle = 45F;

    /// <summary>The default opacity.</summary>
    private const float DefaultOpacity = 0.2F;

    /// <summary>The default grey level of the text.</summary>
    private const float DefaultGray = 0.5F;

    /// <summary>Initializes a new instance of the <see cref="PdfWatermark"/> class.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <param name="image">The image, or <see langword="null"/>.</param>
    private PdfWatermark(string? text, PdfCreatedImage? image)
    {
        Text = text;
        Image = image;
    }

    /// <summary>Gets the text, or <see langword="null"/> for an image watermark.</summary>
    public string? Text { get; }

    /// <summary>Gets the image, or <see langword="null"/> for a text watermark.</summary>
    public PdfCreatedImage? Image { get; }

    /// <summary>Gets the font of a text watermark, or <see langword="null"/> for the flow's heading font, then its body font.</summary>
    public PdfCanvasFont? Font { get; init; }

    /// <summary>Gets the text size in points.</summary>
    public float FontSize { get; init; } = DefaultFontSize;

    /// <summary>Gets the text colour; mid grey by default.</summary>
    public PdfRgbColor Color { get; init; } = new(DefaultGray, DefaultGray, DefaultGray);

    /// <summary>Gets the image width in points, or <see langword="null"/> for half the page width; the height keeps the image's aspect ratio.</summary>
    public float? ImageWidth { get; init; }

    /// <summary>Gets the opacity from 0, invisible, to 1, solid.</summary>
    public float Opacity { get; init; } = DefaultOpacity;

    /// <summary>Gets the angle in degrees, counter-clockwise from the horizontal.</summary>
    public float Angle { get; init; } = DefaultAngle;

    /// <summary>Gets the x of the watermark's centre in points from the left page edge, or <see langword="null"/> for the middle of the page.</summary>
    public float? CenterX { get; init; }

    /// <summary>Gets the y of the watermark's centre in points from the bottom page edge, or <see langword="null"/> for the middle of the page.</summary>
    public float? CenterY { get; init; }

    /// <summary>Gets whether the watermark goes under or over the content.</summary>
    public PdfWatermarkPlacement Placement { get; init; }

    /// <summary>Gets which pages of a flow get the watermark.</summary>
    public PdfPageSelection Pages { get; init; }

    /// <summary>Makes a text watermark.</summary>
    /// <param name="text">The text, without line breaks.</param>
    /// <returns>The watermark.</returns>
    /// <exception cref="ArgumentException">The text is empty or has a line break.</exception>
    public static PdfWatermark FromText(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        if (text.AsSpan().IndexOfAny('\r', '\n') >= 0)
        {
            throw new ArgumentException("Watermark text must not have line breaks.", nameof(text));
        }

        return new(text, null);
    }

    /// <summary>Makes an image watermark.</summary>
    /// <param name="image">The image, added to the same document.</param>
    /// <returns>The watermark.</returns>
    public static PdfWatermark FromImage(PdfCreatedImage image) => new(null, image);

    /// <summary>Checks the sizes, colour and opacity.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range or not finite.</exception>
    internal void Validate()
    {
        Color.Validate();
        ThrowIfOutside(FontSize, float.Epsilon, float.MaxValue, nameof(FontSize));
        ThrowIfOutside(Opacity, 0F, 1F, nameof(Opacity));
        ThrowIfOutside(Angle, float.MinValue, float.MaxValue, nameof(Angle));
        if (ImageWidth is { } width)
        {
            ThrowIfOutside(width, float.Epsilon, float.MaxValue, nameof(ImageWidth));
        }

        if (CenterX is { } x)
        {
            ThrowIfOutside(x, float.MinValue, float.MaxValue, nameof(CenterX));
        }

        if (CenterY is { } y)
        {
            ThrowIfOutside(y, float.MinValue, float.MaxValue, nameof(CenterY));
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)Placement, (uint)PdfWatermarkPlacement.InFront, nameof(Placement));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)Pages, (uint)PdfPageSelection.Even, nameof(Pages));
    }

    /// <summary>Throws when a value is not finite or is outside a range.</summary>
    /// <param name="value">The value.</param>
    /// <param name="min">The smallest allowed value.</param>
    /// <param name="max">The largest allowed value.</param>
    /// <param name="name">The name of the property.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value is NaN, infinite or outside the range.</exception>
    private static void ThrowIfOutside(float value, float min, float max, string name)
    {
        if (!float.IsFinite(value) || value < min || value > max)
        {
            throw new ArgumentOutOfRangeException(name, value, $"The value must be a finite number from {min} to {max}.");
        }
    }
}
