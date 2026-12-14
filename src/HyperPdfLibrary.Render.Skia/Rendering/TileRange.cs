// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using SkiaSharp;

namespace HyperPdfLibrary.Rendering;

/// <summary>The lattice positions of a tiling period that reach an area.</summary>
/// <param name="FirstColumn">The first column.</param>
/// <param name="LastColumn">The last column.</param>
/// <param name="FirstRow">The first row.</param>
/// <param name="LastRow">The last row.</param>
internal readonly record struct TileRange(int FirstColumn, int LastColumn, int FirstRow, int LastRow)
{
    /// <summary>The most copies of a tiling period drawn directly for one shape.</summary>
    internal const int MaxCopies = 1024;

    /// <summary>Finds the positions of a period that reach an area.</summary>
    /// <param name="reach">The area in pattern space.</param>
    /// <param name="tile">One period in pattern space.</param>
    /// <returns>The positions, or null when the range is invalid or exceeds the direct drawing budget.</returns>
    internal static TileRange? Create(SKRect reach, SKRect tile)
    {
        var left = Math.Floor(((double)reach.Left - tile.Left) / tile.Width);
        var right = Math.Floor(((double)reach.Right - tile.Left) / tile.Width);
        var top = Math.Floor(((double)reach.Top - tile.Top) / tile.Height);
        var bottom = Math.Floor(((double)reach.Bottom - tile.Top) / tile.Height);
        if (!ValidInterval(left, right) || !ValidInterval(top, bottom))
        {
            return null;
        }

        return (right - left + 1) * (bottom - top + 1) <= MaxCopies ? new((int)left, (int)right, (int)top, (int)bottom) : null;
    }

    /// <summary>Checks the ordered endpoints before narrowing them to lattice coordinates.</summary>
    /// <param name="first">The first position.</param>
    /// <param name="last">The last position.</param>
    /// <returns>Whether both endpoints fit and the interval is ordered.</returns>
    private static bool ValidInterval(double first, double last) => first >= int.MinValue && last <= int.MaxValue && first <= last;
}
