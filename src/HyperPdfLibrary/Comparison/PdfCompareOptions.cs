// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Comparison;

/// <summary>How <see cref="PdfDocumentComparison"/> matches pages and compares them.</summary>
[DebuggerDisplay("PdfCompareOptions: match {PageMatchThreshold}")]
public sealed record PdfCompareOptions
{
    /// <summary>The default share of words two pages must share to be the same page.</summary>
    private const float DefaultMatch = 0.5F;

    /// <summary>The default largest channel difference that is antialiasing rather than a change.</summary>
    private const int DefaultChannelTolerance = 32;

    /// <summary>The default side of the squares pixel differences are reported in.</summary>
    private const int DefaultTile = 8;

    /// <summary>Gets the options with the defaults.</summary>
    public static PdfCompareOptions Default { get; } = new();

    /// <summary>Gets the share of their words, from 0 to 1, two pages must share to count as the same page, edited or not.</summary>
    public float PageMatchThreshold { get; init; } = DefaultMatch;

    /// <summary>Gets the renderer of the first document, or <see langword="null"/> to compare text only. Pixels are compared when both renderers are given.</summary>
    public PdfPageRenderer? BeforeRenderer { get; init; }

    /// <summary>Gets the renderer of the second document, or <see langword="null"/> to compare text only.</summary>
    public PdfPageRenderer? AfterRenderer { get; init; }

    /// <summary>Gets the pixels per point pages are rendered at for pixel comparison.</summary>
    public float Scale { get; init; } = 1F;

    /// <summary>Gets the largest difference, from 0 to 255, in any colour channel that is taken as antialiasing rather than a change.</summary>
    public int ChannelTolerance { get; init; } = DefaultChannelTolerance;

    /// <summary>Gets the side, in pixels, of the squares changed pixels are gathered into.</summary>
    public int TileSize { get; init; } = DefaultTile;
}
