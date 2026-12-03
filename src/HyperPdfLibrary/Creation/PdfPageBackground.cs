// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// Shapes painted under everything else on a page, reaching the page edges whatever the margins. The page's media box is
/// the page size, and no bleed, trim or crop box is written, so the shapes end exactly at the edge a viewer shows. A
/// printer that cannot print to the edge leaves its own unprinted border; a background does not change that.
/// </summary>
[DebuggerDisplay("PdfPageBackground: {Color}, {Bands.Count} bands, {Rectangles.Count} rectangles")]
public sealed record PdfPageBackground
{
    /// <summary>Gets the colour that fills the whole page, or <see langword="null"/> to leave the page clear.</summary>
    public PdfRgbColor? Color { get; init; }

    /// <summary>Gets the strips along page edges, painted after <see cref="Color"/> in order.</summary>
    public IReadOnlyList<PdfEdgeBand> Bands { get; init; } = [];

    /// <summary>Gets the rectangles in page coordinates, painted after <see cref="Bands"/> in order.</summary>
    public IReadOnlyList<PdfPageRectangle> Rectangles { get; init; } = [];

    /// <summary>Checks the colours and sizes.</summary>
    /// <exception cref="ArgumentNullException">A list is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A colour level is outside 0 to 1, or a size is negative or not finite.</exception>
    internal void Validate()
    {
        Color?.Validate();
        ArgumentNullException.ThrowIfNull(Bands);
        ArgumentNullException.ThrowIfNull(Rectangles);
        ValidateBands(Bands);
        ValidateRectangles(Rectangles);
    }

    /// <summary>Checks the edge strips.</summary>
    /// <param name="bands">The strips.</param>
    /// <exception cref="ArgumentOutOfRangeException">A colour level is outside 0 to 1, the edge is not defined, or a size is negative or not finite.</exception>
    private static void ValidateBands(IReadOnlyList<PdfEdgeBand> bands)
    {
        foreach (var band in bands)
        {
            band.Color.Validate();
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)band.Edge, (uint)PdfPageEdge.Right, nameof(Bands));
            if (!float.IsFinite(band.Size) || band.Size < 0F)
            {
                throw new ArgumentOutOfRangeException(nameof(Bands), band.Size, "A band size must be a finite non-negative number.");
            }
        }
    }

    /// <summary>Checks the rectangles.</summary>
    /// <param name="rectangles">The rectangles.</param>
    /// <exception cref="ArgumentOutOfRangeException">A colour level is outside 0 to 1, or a position or size is not finite, or a size is negative.</exception>
    private static void ValidateRectangles(IReadOnlyList<PdfPageRectangle> rectangles)
    {
        foreach (var rectangle in rectangles)
        {
            rectangle.Color.Validate();
            if (!float.IsFinite(rectangle.X) || !float.IsFinite(rectangle.Y) || !float.IsFinite(rectangle.Width) || !float.IsFinite(rectangle.Height)
                || rectangle.Width < 0F || rectangle.Height < 0F)
            {
                throw new ArgumentOutOfRangeException(nameof(Rectangles), "A rectangle needs a finite position and a finite non-negative size.");
            }
        }
    }
}
