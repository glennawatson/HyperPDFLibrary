// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>Works out the widths of a grid's columns.</summary>
internal static class GridColumns
{
    /// <summary>Works out the width of each column in the room the table has.</summary>
    /// <param name="columns">The columns.</param>
    /// <param name="available">The width the table may take.</param>
    /// <returns>The width of each column in points.</returns>
    /// <exception cref="ArgumentException">There are no columns, or a column's width or weight is not positive.</exception>
    internal static float[] Resolve(IReadOnlyList<PdfGridColumn> columns, float available)
    {
        if (columns.Count == 0)
        {
            throw new ArgumentException("A grid needs at least one column.", nameof(columns));
        }

        // Sums of finite column weights can exceed the range of a float even when every resulting width fits.
        var fixedSum = 0D;
        var starSum = 0D;
        foreach (var column in columns)
        {
            if (column.Value <= 0F || !float.IsFinite(column.Value))
            {
                throw new ArgumentException("A column's width or weight must be a positive number.", nameof(columns));
            }

            if (column.Kind == PdfColumnWidthKind.Fixed)
            {
                fixedSum += column.Value;
            }
            else
            {
                starSum += column.Value;
            }
        }

        var shrink = starSum == 0D && fixedSum > available ? available / fixedSum : 1D;
        var free = Math.Max(0D, available - fixedSum);
        var widths = new float[columns.Count];
        for (var i = 0; i < widths.Length; i++)
        {
            widths[i] = (float)(columns[i].Kind == PdfColumnWidthKind.Fixed ? columns[i].Value * shrink : free * columns[i].Value / starSum);
        }

        return widths;
    }
}
