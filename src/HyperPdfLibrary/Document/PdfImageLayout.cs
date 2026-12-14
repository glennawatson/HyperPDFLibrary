// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Document;

/// <summary>Where an image sits on its page, in points.</summary>
/// <param name="PageWidth">The page width.</param>
/// <param name="PageHeight">The page height.</param>
/// <param name="ImageWidth">The drawn image's width.</param>
/// <param name="ImageHeight">The drawn image's height.</param>
/// <param name="X">The image's left edge.</param>
/// <param name="Y">The image's bottom edge.</param>
[DebuggerDisplay("PdfImageLayout: page {PageWidth}x{PageHeight}, image {ImageWidth}x{ImageHeight} at {X},{Y}")]
internal readonly record struct PdfImageLayout(float PageWidth, float PageHeight, float ImageWidth, float ImageHeight, float X, float Y)
{
    /// <summary>The points in an inch.</summary>
    private const float PointsPerInch = 72;

    /// <summary>Splits spare room into two equal margins.</summary>
    private const float Half = 2;

    /// <summary>Works out the page and where the image sits on it.</summary>
    /// <param name="image">The image.</param>
    /// <param name="options">The page options.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The image or an option is not usable.</exception>
    internal static PdfImageLayout Create(in PdfPageImage image, PdfImagePageOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(image.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(image.Height);
        if (options.Margin is not (>= 0 and <= float.MaxValue))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The margin must be finite and nonnegative.");
        }

        if (options.PaperWidth != 0 || options.PaperHeight != 0)
        {
            return OnPaper(image, options);
        }

        if (!IsDimension(options.Dpi))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Give a finite resolution above zero.");
        }

        var width = Dimension(image.Width * (double)PointsPerInch / options.Dpi);
        var height = Dimension(image.Height * (double)PointsPerInch / options.Dpi);
        return new(width, height, width, height, 0, 0);
    }

    /// <summary>Checks that a dimension can be written as a positive finite PDF coordinate.</summary>
    /// <param name="value">The dimension in points.</param>
    /// <returns>Whether the value is usable.</returns>
    private static bool IsDimension(float value) => value is > 0 and <= float.MaxValue;

    /// <summary>Converts the result of scaling to a PDF coordinate without silently overflowing or rounding to zero.</summary>
    /// <param name="value">The calculated dimension.</param>
    /// <returns>The writable dimension.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The result is not a finite positive coordinate.</exception>
    private static float Dimension(double value) =>
        IsDimension((float)value) ? (float)value : throw new ArgumentOutOfRangeException(nameof(value), "The scaled image does not fit in PDF coordinates.");

    /// <summary>Fits an image on paper, centred, inside the margin.</summary>
    /// <param name="image">The image.</param>
    /// <param name="options">The page options.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The paper is not finite or the margin leaves no room.</exception>
    private static PdfImageLayout OnPaper(in PdfPageImage image, PdfImagePageOptions options)
    {
        var border = (double)options.Margin * Half;
        var roomWidth = Dimension(options.PaperWidth - border);
        var roomHeight = Dimension(options.PaperHeight - border);
        var scale = Math.Min((double)roomWidth / image.Width, (double)roomHeight / image.Height);
        var width = Dimension(image.Width * scale);
        var height = Dimension(image.Height * scale);
        return new(options.PaperWidth, options.PaperHeight, width, height, (options.PaperWidth - width) / Half, (options.PaperHeight - height) / Half);
    }
}
