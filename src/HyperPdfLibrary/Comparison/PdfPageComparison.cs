// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Comparison;

/// <summary>How one page of the first document compares with one of the second.</summary>
/// <param name="BeforeIndex">The zero based page in the first document, or -1 for an inserted page.</param>
/// <param name="AfterIndex">The zero based page in the second document, or -1 for a deleted page.</param>
/// <param name="Kind">How the page differs.</param>
/// <param name="Similarity">The share of their words the two pages share, from 0 to 1.</param>
/// <param name="TextChanges">The runs of words that differ.</param>
/// <param name="RotationChanged">Whether the page's rotation differs.</param>
/// <param name="PixelRegions">
/// Where the rendered pages differ beyond the antialiasing tolerance, in points from the page's top left as shown; empty when
/// pixels were not compared or match.
/// </param>
/// <param name="ChangedPixels">How many pixels differ beyond the tolerance.</param>
[DebuggerDisplay("PdfPageComparison: {BeforeIndex} to {AfterIndex}, {Kind}")]
public sealed record PdfPageComparison(
    int BeforeIndex,
    int AfterIndex,
    PdfPageChangeKind Kind,
    float Similarity,
    IReadOnlyList<PdfTextChange> TextChanges,
    bool RotationChanged,
    IReadOnlyList<PdfViewerRect> PixelRegions,
    int ChangedPixels)
{
    /// <summary>Gets a value indicating whether the text differs: a change to content, not only to how it is drawn.</summary>
    public bool HasTextChanges => TextChanges.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the rendered pages differ. Pixels that differ while the text does not point to changed
    /// graphics or images, or to the same content drawn differently.
    /// </summary>
    public bool HasVisualChanges => ChangedPixels > 0;
}
