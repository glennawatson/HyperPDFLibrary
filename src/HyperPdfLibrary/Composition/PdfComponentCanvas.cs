// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Where a component draws: rectangles, lines, paths, text and images in points from its bottom left corner. The drawing is
/// recorded, not written, and the composer places it on the page, splits it between pages at the component's break points and
/// tags it with the component's structure element.
/// </summary>
[DebuggerDisplay("PdfComponentCanvas: {Width} x {Height}, {Count} commands")]
public sealed class PdfComponentCanvas
{
    /// <summary>The recorded commands.</summary>
    private readonly List<DrawCommand> _commands = [];

    /// <summary>The structure node the drawing belongs to, or <see langword="null"/> for an artifact.</summary>
    private readonly StructNode? _node;

    /// <summary>The kind of artifact the drawing is when it has no node.</summary>
    private readonly PdfArtifactKind _artifact;

    /// <summary>Initializes a new instance of the <see cref="PdfComponentCanvas"/> class.</summary>
    /// <param name="width">The component's width.</param>
    /// <param name="height">The component's height.</param>
    /// <param name="styles">The document's styles.</param>
    /// <param name="node">The structure node, or <see langword="null"/>.</param>
    /// <param name="artifact">The kind of artifact when there is no node.</param>
    internal PdfComponentCanvas(float width, float height, PdfStyleSheet styles, StructNode? node, PdfArtifactKind artifact)
    {
        Width = width;
        Height = height;
        Styles = styles;
        _node = node;
        _artifact = artifact;
    }

    /// <summary>Gets the component's width in points.</summary>
    public float Width { get; }

    /// <summary>Gets the component's height in points.</summary>
    public float Height { get; }

    /// <summary>Gets the document's styles, for fonts and colours.</summary>
    public PdfStyleSheet Styles { get; }

    /// <summary>Gets the number of commands recorded.</summary>
    public int Count => _commands.Count;

    /// <summary>Gets the recorded commands.</summary>
    internal List<DrawCommand> Commands => _commands;

    /// <summary>Measures the width of a line of text.</summary>
    /// <param name="font">The font.</param>
    /// <param name="size">The size in points.</param>
    /// <param name="text">The text.</param>
    /// <returns>The width in points.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    public static float MeasureText(PdfCanvasFont font, float size, string text)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(text);
        return font.Measure(text, size);
    }

    /// <summary>Fills a rectangle.</summary>
    /// <param name="box">The rectangle.</param>
    /// <param name="color">The colour.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void FillRectangle(PdfCanvasBox box, PdfCanvasColor color) => _commands.Add(new FillCommand(_node, _artifact, box, color));

    /// <summary>Strokes a straight line.</summary>
    /// <param name="pen">The pen.</param>
    /// <param name="x1">The x of the start.</param>
    /// <param name="y1">The y of the start.</param>
    /// <param name="x2">The x of the end.</param>
    /// <param name="y2">The y of the end.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pen"/> is <see langword="null"/>.</exception>
    public void StrokeLine(PdfPen pen, float x1, float y1, float x2, float y2)
    {
        ArgumentNullException.ThrowIfNull(pen);
        _commands.Add(new StrokeCommand(_node, _artifact, pen, new(x1, y1), new(x2, y2)));
    }

    /// <summary>Fills and strokes a path; either may be left out.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fill">The fill colour, or <see langword="null"/> for none.</param>
    /// <param name="pen">The outline, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public void DrawPath(PdfComponentPath path, PdfCanvasColor? fill, PdfPen? pen)
    {
        ArgumentNullException.ThrowIfNull(path);
        _commands.Add(new PathCommand(_node, _artifact, path.Offset(0F, 0F), fill, pen));
    }

    /// <summary>Draws a line of text with its baseline at a point.</summary>
    /// <param name="font">The font.</param>
    /// <param name="size">The size in points.</param>
    /// <param name="color">The colour.</param>
    /// <param name="x">The x of the start of the text.</param>
    /// <param name="y">The y of the baseline.</param>
    /// <param name="text">The text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    public void DrawText(PdfCanvasFont font, float size, PdfCanvasColor color, float x, float y, string text)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 0)
        {
            _commands.Add(new TextCommand(_node, _artifact, font, size, color, x, y, text));
        }
    }

    /// <summary>Draws an image scaled to a rectangle.</summary>
    /// <param name="image">The image.</param>
    /// <param name="box">The rectangle.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawImage(PdfCreatedImage image, PdfCanvasBox box) => _commands.Add(new ImageCommand(_node, _artifact, image, box));

    /// <summary>Draws an SVG picture scaled to a rectangle, as vector content the document writes once for the picture.</summary>
    /// <param name="image">The picture.</param>
    /// <param name="box">The rectangle.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public void DrawSvg(PdfSvgImage image, PdfCanvasBox box)
    {
        ArgumentNullException.ThrowIfNull(image);
        _commands.Add(new SvgCommand(_node, _artifact, image, box));
    }
}
