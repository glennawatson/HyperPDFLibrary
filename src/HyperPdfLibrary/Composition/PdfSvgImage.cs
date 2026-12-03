// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A vector picture read from SVG, drawn as vector content and never turned into pixels. Use it as the component of a
/// <see cref="PdfCustomBlock"/> (see <see cref="ToBlock"/>) or a <see cref="PdfInlineGraphic"/>, or draw it from another
/// component with <see cref="PdfComponentCanvas.DrawSvg"/>. A document writes each picture once, as a form, however many
/// times it is drawn.
/// </summary>
/// <remarks>
/// The subset read is: <c>svg</c>, <c>g</c>, <c>a</c>, <c>use</c> and <c>symbol</c>; <c>path</c>, <c>rect</c>, <c>circle</c>,
/// <c>ellipse</c>, <c>line</c>, <c>polyline</c> and <c>polygon</c>; one-line <c>text</c> in the bundled typefaces; transforms;
/// <c>viewBox</c> with <c>preserveAspectRatio</c>; fills, strokes, dashes and opacity; linear and radial gradients; and clip
/// paths. Images, filters, masks, patterns, markers, CSS style sheets, scripts and animation are skipped, each with a note in
/// <see cref="Warnings"/>. Document type declarations are refused, and nothing outside the text is ever fetched.
/// </remarks>
[DebuggerDisplay("PdfSvgImage: {Width} x {Height}")]
public sealed class PdfSvgImage : IPdfComponent
{
    /// <summary>Initializes a new instance of the <see cref="PdfSvgImage"/> class.</summary>
    /// <param name="scene">The picture read.</param>
    /// <param name="warnings">The notes about what was skipped.</param>
    /// <param name="title">The picture's title, or <see langword="null"/>.</param>
    private PdfSvgImage(SvgScene scene, List<string> warnings, string? title)
    {
        Scene = scene;
        Warnings = warnings;
        Title = title;
    }

    /// <summary>Gets the picture's width in points, from its <c>width</c> or view box.</summary>
    public float Width => Scene.Width;

    /// <summary>Gets the picture's height in points, from its <c>height</c> or view box.</summary>
    public float Height => Scene.Height;

    /// <summary>Gets the picture's title, from its first <c>title</c> element, or <see langword="null"/> when it has none.</summary>
    public string? Title { get; }

    /// <summary>Gets a note for each thing in the SVG that was skipped or drawn differently from what it asks.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Gets the picture read.</summary>
    internal SvgScene Scene { get; }

    /// <summary>Reads SVG with the default limits.</summary>
    /// <param name="svg">The SVG.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="svg"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The text is not well formed SVG, has a document type declaration, or is over a limit.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PdfSvgImage Parse(string svg) => Parse(svg, PdfSvgOptions.Default);

    /// <summary>Reads SVG.</summary>
    /// <param name="svg">The SVG.</param>
    /// <param name="options">The limits.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="svg"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The text is not well formed SVG, has a document type declaration, or is over a limit.</exception>
    public static PdfSvgImage Parse(string svg, PdfSvgOptions options)
    {
        ArgumentNullException.ThrowIfNull(svg);
        ArgumentNullException.ThrowIfNull(options);
        var warnings = new List<string>();
        var scene = SvgParser.Parse(svg, options, warnings, out var title);
        return new(scene, warnings, title);
    }

    /// <summary>Makes a figure block of the picture, whose alternative text is the picture's title.</summary>
    /// <returns>The block.</returns>
    public PdfCustomBlock ToBlock() => new(this) { AlternativeText = Title };

    /// <summary>Works out the picture's size: its own size, made smaller to fit the width available and keeping its shape.</summary>
    /// <param name="context">The room available.</param>
    /// <returns>The size.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public PdfComponentSize Measure(PdfComponentMeasureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var scale = Width > context.AvailableWidth && Width > 0F ? context.AvailableWidth / Width : 1F;
        return new(Width * scale, Height * scale);
    }

    /// <summary>Draws the picture filling the component's box.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/> is <see langword="null"/>.</exception>
    public void Draw(PdfComponentCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        canvas.DrawSvg(this, new(0F, 0F, canvas.Width, canvas.Height));
    }
}
