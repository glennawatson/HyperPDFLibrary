// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>Fits an SVG view box into its viewport as <c>preserveAspectRatio</c> asks.</summary>
internal static class SvgViewBox
{
    /// <summary>Half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>The length of an alignment's x or y part, such as <c>xMid</c>.</summary>
    private const int AxisLength = 4;

    /// <summary>The length of a full alignment, such as <c>xMidYMax</c>.</summary>
    private const int AlignLength = 8;

    /// <summary>Makes the transform from the view box to the viewport.</summary>
    /// <param name="aspect">The <c>preserveAspectRatio</c> value, or <see langword="null"/> for the default <c>xMidYMid meet</c>.</param>
    /// <param name="box">The view box: its left edge, top edge, width and height.</param>
    /// <param name="viewport">The viewport's width and height.</param>
    /// <param name="clip">Set when the view box is sliced, so content outside the viewport must be cut off.</param>
    /// <returns>The transform.</returns>
    internal static Matrix3x2 Fit(string? aspect, Vector4 box, Vector2 viewport, out bool clip)
    {
        var (minX, minY, boxWidth, boxHeight) = (box.X, box.Y, box.Z, box.W);
        var (width, height) = (viewport.X, viewport.Y);
        var parts = (aspect ?? "xMidYMid meet").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var align = parts.Length > 0 ? parts[0] : "xMidYMid";
        clip = parts.Length > 1 && parts[1] == "slice";
        var sx = width / boxWidth;
        var sy = height / boxHeight;
        if (align == "none")
        {
            clip = false;
            return Matrix3x2.CreateTranslation(-minX, -minY) * Matrix3x2.CreateScale(sx, sy);
        }

        var scale = clip ? MathF.Max(sx, sy) : MathF.Min(sx, sy);
        var tx = Offset(align, 0, width - (boxWidth * scale));
        var ty = Offset(align, AxisLength, height - (boxHeight * scale));
        return Matrix3x2.CreateTranslation(-minX, -minY) * Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(tx, ty);
    }

    /// <summary>Works out how far one axis moves for its alignment.</summary>
    /// <param name="align">The alignment, such as <c>xMinYMax</c>.</param>
    /// <param name="start">Where the axis's part starts in it.</param>
    /// <param name="spare">The room left on the axis.</param>
    /// <returns>The distance.</returns>
    private static float Offset(string align, int start, float spare)
    {
        var part = align.Length == AlignLength ? align.AsSpan(start + 1, AxisLength - 1) : "Mid";
        return part switch
        {
            "Min" => 0F,
            "Max" => spare,
            _ => spare * Half,
        };
    }
}
