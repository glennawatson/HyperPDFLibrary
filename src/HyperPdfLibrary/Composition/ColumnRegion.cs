// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A band of a page laid out in columns: where each column is, which one the text is in, how far down each was filled, and for
/// a balanced band how tall the columns before the last may be.
/// </summary>
[DebuggerDisplay("ColumnRegion: {Id}, column {Index} of {Count}")]
internal sealed class ColumnRegion
{
    /// <summary>Initializes a new instance of the <see cref="ColumnRegion"/> class.</summary>
    /// <param name="id">The region's number in the pass.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="offsets">The left edge of each column, from the left of the text area.</param>
    /// <param name="widths">The width of each column.</param>
    /// <param name="top">The y of the top of the band.</param>
    /// <param name="balanceHeight">How tall the columns before the last may be, or <see langword="null"/> for no limit.</param>
    internal ColumnRegion(int id, PdfColumns columns, float[] offsets, float[] widths, float top, float? balanceHeight)
    {
        Id = id;
        Columns = columns;
        Offsets = offsets;
        Widths = widths;
        Top = top;
        BalanceHeight = balanceHeight;
        Lowest = new float[offsets.Length];
        Array.Fill(Lowest, top);
    }

    /// <summary>Gets the region's number in the pass.</summary>
    internal int Id { get; }

    /// <summary>Gets the columns.</summary>
    internal PdfColumns Columns { get; }

    /// <summary>Gets the left edge of each column, from the left of the text area.</summary>
    internal float[] Offsets { get; }

    /// <summary>Gets the width of each column.</summary>
    internal float[] Widths { get; }

    /// <summary>Gets the y of the top of the band.</summary>
    internal float Top { get; }

    /// <summary>Gets how tall the columns before the last may be, or <see langword="null"/> for no limit.</summary>
    internal float? BalanceHeight { get; }

    /// <summary>Gets the lowest y each column was filled to.</summary>
    internal float[] Lowest { get; }

    /// <summary>Gets or sets the column the text is in, counted from 0.</summary>
    internal int Index { get; set; }

    /// <summary>Gets the number of columns.</summary>
    internal int Count => Offsets.Length;

    /// <summary>Gets a value indicating whether the text is in the last column.</summary>
    internal bool InLastColumn => Index >= Offsets.Length - 1;

    /// <summary>Works out where the columns of a band go, reporting and correcting columns that cannot be used as given.</summary>
    /// <param name="env">The layout, for reporting.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="width">The width of the text area.</param>
    /// <param name="offsets">The left edge of each column.</param>
    /// <param name="widths">The width of each column.</param>
    internal static void Measure(LayoutEnv env, PdfColumns columns, float width, out float[] offsets, out float[] widths)
    {
        var count = columns.Count;
        var gap = MathF.Max(0F, columns.Gap);
        var room = width - (gap * (count - 1));
        if (count < 1 || !(room > count))
        {
            env.Report(PdfComposeIssue.InvalidGeometry, PdfComposeSeverity.Warning, $"{count} columns with a gap of {gap} points do not fit a text area {width} points wide; one column is used.");
            offsets = [0F];
            widths = [width];
            return;
        }

        var shares = GetShares(env, columns, count);

        // Valid shares may be as large as float.MaxValue. Only the final, bounded column width is a float.
        var total = 0D;
        foreach (var share in shares)
        {
            total += share;
        }

        offsets = new float[count];
        widths = new float[count];
        var x = 0F;
        for (var i = 0; i < count; i++)
        {
            offsets[i] = x;
            widths[i] = (float)(room * (shares[i] / total));
            x += widths[i] + gap;
        }
    }

    /// <summary>Gets the y of the bottom of the column the text is in.</summary>
    /// <param name="pageBottom">The y of the bottom of the text area.</param>
    /// <returns>The y.</returns>
    internal float GetBottom(float pageBottom) =>
        BalanceHeight is { } height && !InLastColumn ? MathF.Max(pageBottom, Top - height) : pageBottom;

    /// <summary>Gets the lowest y any column was filled to.</summary>
    /// <returns>The y.</returns>
    internal float GetLowest()
    {
        var lowest = Top;
        foreach (var y in Lowest)
        {
            lowest = MathF.Min(lowest, y);
        }

        return lowest;
    }

    /// <summary>Gets the total height of the content in all the columns.</summary>
    /// <returns>The height in points.</returns>
    internal float GetContentHeight()
    {
        var height = 0F;
        foreach (var y in Lowest)
        {
            height += Top - y;
        }

        return height;
    }

    /// <summary>Gets the relative width of each column.</summary>
    /// <param name="env">The layout, for reporting.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="count">The number of columns.</param>
    /// <returns>The shares.</returns>
    private static float[] GetShares(LayoutEnv env, PdfColumns columns, int count)
    {
        var shares = new float[count];
        if (columns.Widths is { } given && given.Count == count && AllPositive(given))
        {
            for (var i = 0; i < count; i++)
            {
                shares[i] = given[i];
            }

            return shares;
        }

        if (columns.Widths is not null)
        {
            env.Report(PdfComposeIssue.InvalidGeometry, PdfComposeSeverity.Warning, $"The column widths must be {count} positive numbers; equal columns are used.");
        }

        Array.Fill(shares, 1F);
        return shares;
    }

    /// <summary>Determines whether every width is a positive number.</summary>
    /// <param name="widths">The widths.</param>
    /// <returns><see langword="true"/> when they all are.</returns>
    private static bool AllPositive(IReadOnlyList<float> widths)
    {
        foreach (var width in widths)
        {
            if (!(width > 0F) || !float.IsFinite(width))
            {
                return false;
            }
        }

        return true;
    }
}
