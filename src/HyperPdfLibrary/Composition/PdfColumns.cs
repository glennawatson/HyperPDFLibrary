// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// The columns a section's text flows through: down the first column, then the next, then onto the next page. Footnotes sit at
/// the foot of the column their number is in, as wide as that column. A block with <see cref="PdfBlock.SpanColumns"/> crosses every
/// column; the columns above it are balanced so they end level, and the columns start again below it.
/// </summary>
/// <param name="Count">The number of columns, 1 or more.</param>
[DebuggerDisplay("PdfColumns: {Count}")]
public sealed record PdfColumns(int Count)
{
    /// <summary>The default gap between columns in points, a quarter inch.</summary>
    private const float DefaultGap = 18F;

    /// <summary>Gets the gap between columns in points.</summary>
    public float Gap { get; init; } = DefaultGap;

    /// <summary>
    /// Gets the width of each column as a share of the room the columns have, such as 2 and 1 for a wide column and a narrow
    /// one, or <see langword="null"/> for columns of equal width. The list must have <see cref="Count"/> entries.
    /// </summary>
    public IReadOnlyList<float>? Widths { get; init; }

    /// <summary>Gets the line drawn down the middle of each gap, or <see langword="null"/> for none.</summary>
    public PdfBorderSide? Rule { get; init; }

    /// <summary>Gets a value indicating whether the columns on the section's last page are balanced so they end level.</summary>
    public bool Balance { get; init; }

    /// <summary>Makes equal columns.</summary>
    /// <param name="count">The number of columns.</param>
    /// <returns>The columns.</returns>
    public static PdfColumns Of(int count) => new(count);
}
