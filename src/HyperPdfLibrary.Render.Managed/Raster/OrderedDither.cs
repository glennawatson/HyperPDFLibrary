// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperPdfLibrary.Render.Managed.Raster;

/// <summary>Alternates colour rounding between adjacent pixels, without moving the shape or changing its alpha.</summary>
internal static class OrderedDither
{
    /// <summary>The rounding offset without dithering.</summary>
    internal const float Centre = 0.5F;

    /// <summary>The lower rounding offset.</summary>
    internal const float Low = 0.25F;

    /// <summary>The higher rounding offset.</summary>
    internal const float High = 0.75F;

    /// <summary>Tests for the high phase of the pattern.</summary>
    /// <param name="x">The pixel column.</param>
    /// <param name="y">The pixel row.</param>
    /// <returns>Whether the pixel rounds up earlier.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsHigh(int x, int y) => ((x ^ y) & 1) != 0;

    /// <summary>Gets the alternate rounding offset when a shading uses dithering.</summary>
    /// <param name="enabled">Whether to dither.</param>
    /// <param name="x">The pixel column.</param>
    /// <param name="y">The pixel row.</param>
    /// <returns>The rounding offset.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float Offset(bool enabled, int x, int y)
    {
        if (!enabled)
        {
            return Centre;
        }

        return IsHigh(x, y) ? High : Low;
    }
}
