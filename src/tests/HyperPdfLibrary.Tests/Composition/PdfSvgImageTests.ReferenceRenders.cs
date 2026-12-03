// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>
/// Compares whole renders of SVG pictures with reference pictures worked out here from the SVG rules for view boxes, aspect
/// ratios, clipping and gradients, without going through the SVG reader.
/// </summary>
public sealed partial class PdfSvgImageTests
{
    /// <summary>The side of a 200 pixel picture, in points.</summary>
    private const float LargeSide = 150F;

    /// <summary>Half the side of a 200 pixel picture, in points.</summary>
    private const float LargeHalf = LargeSide / 2F;

    /// <summary>A quarter of the side of a 200 pixel picture, in points.</summary>
    private const float LargeQuarter = LargeSide / 4F;

    /// <summary>The side of a 100 pixel picture, in points.</summary>
    private const float SmallSide = 75F;

    /// <summary>The centre of a 100 pixel picture, in points.</summary>
    private const float SmallCentre = SmallSide / 2F;

    /// <summary>The radius of the clip test's circle, 30 pixels in points.</summary>
    private const float ClipRadius = 22.5F;

    /// <summary>Where the stop-offset test's first stop is, as a share of the picture.</summary>
    private const float FirstStop = 0.25F;

    /// <summary>Where the stop-offset test's last stop is, as a share of the picture.</summary>
    private const float LastStop = 0.75F;

    /// <summary>How far past the picture's edges the comparison looks for paint that should have been clipped, in points.</summary>
    private const int Surround = 40;

    /// <summary>The fewest pixels each comparison must check, so a picture drawn nowhere cannot pass.</summary>
    private const int MinimumCompared = 4000;

    /// <summary>The largest difference between neighbouring reference colours away from an edge.</summary>
    private const int HalfTolerance = ColorTolerance / 2;

    /// <summary>The offset from a pixel's corner to its centre.</summary>
    private const float PixelCentre = 0.5F;

    /// <summary>The largest channel value.</summary>
    private const int FullChannel = 255;

    /// <summary>The open tag of a 200 by 200 pixel picture with a 2:1 view box.</summary>
    private const string WideViewBox = """<svg xmlns="http://www.w3.org/2000/svg" width="200" height="200" viewBox="0 0 100 50" preserveAspectRatio=""";

    /// <summary>The open tag of a 100 by 100 pixel picture.</summary>
    private const string SmallPicture = """<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">""";

    /// <summary>A square of the picture filled with a gradient named <c>g</c>.</summary>
    private const string GradientSquare = """<rect width="100" height="100" fill="url(#g)"/></svg>""";

    /// <summary>A wide view box met in the middle is scaled to the width and centred top to bottom.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task MetViewBoxMatchesReference() =>
        AssertMatchesAsync(
            $"{WideViewBox}\"xMidYMid meet\"><rect width=\"100\" height=\"50\" fill=\"red\"/></svg>",
            LargeSide,
            static (_, y) => y is >= LargeQuarter and <= LargeSide - LargeQuarter ? Red : White);

    /// <summary>A wide view box met at the bottom is scaled to the width and placed against the bottom edge.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task BottomAlignedViewBoxMatchesReference() =>
        AssertMatchesAsync(
            $"{WideViewBox}\"xMaxYMax meet\"><rect width=\"100\" height=\"50\" fill=\"red\"/></svg>",
            LargeSide,
            static (_, y) => y >= LargeHalf ? Red : White);

    /// <summary>A wide view box sliced in the middle fills the height, and the parts past the sides are clipped away.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task SlicedViewBoxMatchesReference() =>
        AssertMatchesAsync(
            $"{WideViewBox}\"xMidYMid slice\"><rect width=\"50\" height=\"50\" fill=\"red\"/><rect x=\"50\" width=\"50\" height=\"50\" fill=\"blue\"/></svg>",
            LargeSide,
            static (x, _) => x < LargeHalf ? Red : Blue);

    /// <summary>A view box with no aspect ratio kept is stretched to fill the picture both ways.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task StretchedViewBoxMatchesReference() =>
        AssertMatchesAsync(
            $"{WideViewBox}\"none\"><rect width=\"50\" height=\"25\" fill=\"red\"/><rect x=\"50\" y=\"25\" width=\"50\" height=\"25\" fill=\"blue\"/></svg>",
            LargeSide,
            static (x, y) => (x < LargeHalf, y < LargeHalf) switch
            {
                (true, true) => Red,
                (false, false) => Blue,
                _ => White,
            });

    /// <summary>A circular clip path keeps the fill inside the circle and nowhere else.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task ClipPathMatchesReference() =>
        AssertMatchesAsync(
            $"""{SmallPicture}<clipPath id="c"><circle cx="50" cy="50" r="30"/></clipPath><rect width="100" height="100" fill="red" clip-path="url(#c)"/></svg>""",
            SmallSide,
            static (x, y) => Distance(x, y, SmallCentre, SmallCentre) <= ClipRadius ? Red : White);

    /// <summary>A linear gradient across the picture blends evenly from its first colour to its last.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task LinearGradientMatchesReference() =>
        AssertMatchesAsync(
            $"""{SmallPicture}<linearGradient id="g"><stop offset="0" stop-color="red"/><stop offset="1" stop-color="blue"/></linearGradient>{GradientSquare}""",
            SmallSide,
            static (x, _) => Blend(x / SmallSide));

    /// <summary>A downward gradient with inset stops keeps its end colours before the first stop and after the last.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task GradientStopsMatchReference() =>
        AssertMatchesAsync(
            $"""{SmallPicture}<linearGradient id="g" x2="0" y2="1"><stop offset="0.25" stop-color="red"/><stop offset="0.75" stop-color="blue"/></linearGradient>{GradientSquare}""",
            SmallSide,
            static (_, y) => Blend(((y / SmallSide) - FirstStop) / (LastStop - FirstStop)));

    /// <summary>A radial gradient blends outwards from the centre and keeps its last colour past the radius.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task RadialGradientMatchesReference() =>
        AssertMatchesAsync(
            $"""{SmallPicture}<radialGradient id="g"><stop offset="0" stop-color="red"/><stop offset="1" stop-color="blue"/></radialGradient>{GradientSquare}""",
            SmallSide,
            static (x, y) => Blend(Distance(x, y, SmallCentre, SmallCentre) / SmallCentre));

    /// <summary>
    /// Renders a picture and checks every pixel in and around it against the reference. Pixels whose reference colour changes
    /// sharply within a point are edges, where antialiasing may blend, so they are left out.
    /// </summary>
    /// <param name="svg">The picture.</param>
    /// <param name="side">The picture's side in points.</param>
    /// <param name="reference">The colour at a point inside the picture, measured in points from its top left corner.</param>
    /// <returns>A task.</returns>
    private static async Task AssertMatchesAsync(string svg, float side, Func<float, float, Rgb> reference)
    {
        var pixels = await RenderAsync(svg);
        var compared = 0;
        var mismatches = 0;
        string? first = null;
        const int Start = (int)CompositionKit.Margin;
        var end = (int)(Start + side) + Surround;
        for (var y = Start; y < Math.Min(end, pixels.Height); y++)
        {
            for (var x = Start; x < Math.Min(end, pixels.Width); x++)
            {
                if (!TryExpected(reference, side, x + PixelCentre - CompositionKit.Margin, y + PixelCentre - CompositionKit.Margin, out var expected))
                {
                    continue;
                }

                compared++;
                if (pixels.IsNear(x, y, expected, ColorTolerance))
                {
                    continue;
                }

                mismatches++;
                first ??= $"{pixels.Describe(x, y)}, expected {expected}";
            }
        }

        await Assert.That(compared).IsGreaterThan(MinimumCompared);
        await Assert.That(mismatches).IsEqualTo(0).Because(first ?? string.Empty);
    }

    /// <summary>Gets the reference colour at a point, unless the point is on an edge.</summary>
    /// <param name="reference">The picture's reference.</param>
    /// <param name="side">The picture's side in points.</param>
    /// <param name="x">The point's x from the picture's left.</param>
    /// <param name="y">The point's y from the picture's top.</param>
    /// <param name="expected">The colour.</param>
    /// <returns><see langword="true"/> when the point is clear of edges.</returns>
    private static bool TryExpected(Func<float, float, Rgb> reference, float side, float x, float y, out Rgb expected)
    {
        expected = ColourAt(reference, side, x, y);
        return Near(expected, ColourAt(reference, side, x - 1F, y))
            && Near(expected, ColourAt(reference, side, x + 1F, y))
            && Near(expected, ColourAt(reference, side, x, y - 1F))
            && Near(expected, ColourAt(reference, side, x, y + 1F));
    }

    /// <summary>Gets the reference colour at a point, white outside the picture.</summary>
    /// <param name="reference">The picture's reference.</param>
    /// <param name="side">The picture's side in points.</param>
    /// <param name="x">The point's x from the picture's left.</param>
    /// <param name="y">The point's y from the picture's top.</param>
    /// <returns>The colour.</returns>
    private static Rgb ColourAt(Func<float, float, Rgb> reference, float side, float x, float y) =>
        x < 0F || y < 0F || x > side || y > side ? White : reference(x, y);

    /// <summary>Determines whether two reference colours are close enough that a pixel between them is not an edge.</summary>
    /// <param name="a">One colour.</param>
    /// <param name="b">The other colour.</param>
    /// <returns><see langword="true"/> when every channel is within half the tolerance.</returns>
    private static bool Near(Rgb a, Rgb b) =>
        Math.Abs(a.Red - b.Red) <= HalfTolerance && Math.Abs(a.Green - b.Green) <= HalfTolerance && Math.Abs(a.Blue - b.Blue) <= HalfTolerance;

    /// <summary>Blends red to blue, keeping the end colours outside the range.</summary>
    /// <param name="t">How far along the blend, from 0 to 1.</param>
    /// <returns>The colour.</returns>
    private static Rgb Blend(float t)
    {
        var share = Math.Clamp(t, 0F, 1F);
        return new((int)MathF.Round(FullChannel * (1F - share)), 0, (int)MathF.Round(FullChannel * share));
    }

    /// <summary>Gets the distance between two points.</summary>
    /// <param name="x">The first point's x.</param>
    /// <param name="y">The first point's y.</param>
    /// <param name="centreX">The second point's x.</param>
    /// <param name="centreY">The second point's y.</param>
    /// <returns>The distance.</returns>
    private static float Distance(float x, float y, float centreX, float centreY) => MathF.Sqrt(((x - centreX) * (x - centreX)) + ((y - centreY) * (y - centreY)));
}
