// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.TextLayer;

/// <summary>How <see cref="PdfOcrOrchestrator"/> finds regions, renders them, and keeps the words found.</summary>
[DebuggerDisplay("PdfOcrOptions: scale {Scale}, confidence {MinimumConfidence}")]
public sealed record PdfOcrOptions
{
    /// <summary>The default pixels per point: 300 dots per inch.</summary>
    private const float DefaultScale = 300F / 72F;

    /// <summary>The default most pixels one region is rendered with.</summary>
    private const long DefaultMaximumPixels = 40_000_000;

    /// <summary>The default lowest confidence kept.</summary>
    private const float DefaultConfidence = 0.5F;

    /// <summary>The default shortest side of a region, in points.</summary>
    private const float DefaultSmallestSide = 24F;

    /// <summary>The default most glyphs a region may already hold and still be recognised.</summary>
    private const int DefaultExistingGlyphs = 3;

    /// <summary>Gets the options with the defaults.</summary>
    public static PdfOcrOptions Default { get; } = new();

    /// <summary>
    /// Gets the renderer that draws each region for the recogniser, or <see langword="null"/> to pass only the region's
    /// geometry. It must render the same document.
    /// </summary>
    public PdfPageRenderer? Renderer { get; init; }

    /// <summary>Gets the pixels per point regions are rendered at, before <see cref="MaximumPixels"/> lowers it.</summary>
    public float Scale { get; init; } = DefaultScale;

    /// <summary>Gets the most pixels one region is rendered with; larger regions get a lower scale, which bounds memory.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfOcrOrchestrator.RecogniseAsync"/> sizes a region and this value is less than one.</exception>
    public long MaximumPixels { get; init; } = DefaultMaximumPixels;

    /// <summary>Gets the lowest confidence, from 0 to 1, a word needs to be kept; words below are reported and not written.</summary>
    public float MinimumConfidence { get; init; } = DefaultConfidence;

    /// <summary>Gets the shortest side, in points, an image needs to be recognised.</summary>
    public float SmallestSide { get; init; } = DefaultSmallestSide;

    /// <summary>
    /// Gets the most glyphs an image region may already hold, visible or invisible, and still be recognised. More means the
    /// region already has text, such as an earlier text layer, and it is not recognised again.
    /// </summary>
    public int ExistingGlyphLimit { get; init; } = DefaultExistingGlyphs;

    /// <summary>Gets a value indicating whether the kept words are written to each page as an invisible, searchable text layer.</summary>
    public bool WriteTextLayer { get; init; } = true;
}
