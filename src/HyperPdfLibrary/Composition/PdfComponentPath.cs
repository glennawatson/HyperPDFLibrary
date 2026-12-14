// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;

namespace HyperPdfLibrary.Composition;

/// <summary>A path of lines and curves for a <see cref="PdfComponentCanvas"/>, in points from the bottom left corner of the component.</summary>
[DebuggerDisplay("PdfComponentPath: {Count} segments")]
public sealed class PdfComponentPath
{
    /// <summary>The segments, in order.</summary>
    private readonly List<PathSegment> _segments = [];

    /// <summary>Gets the number of segments.</summary>
    public int Count => _segments.Count;

    /// <summary>Gets the segments, in order.</summary>
    internal List<PathSegment> Segments => _segments;

    /// <summary>Starts a new part of the path at a point.</summary>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <returns>This path.</returns>
    public PdfComponentPath MoveTo(float x, float y)
    {
        _segments.Add(new(PathSegmentKind.Move, new(x, y), default, default));
        return this;
    }

    /// <summary>Adds a straight line to a point.</summary>
    /// <param name="x">The x.</param>
    /// <param name="y">The y.</param>
    /// <returns>This path.</returns>
    public PdfComponentPath LineTo(float x, float y)
    {
        _segments.Add(new(PathSegmentKind.Line, new(x, y), default, default));
        return this;
    }

    /// <summary>Adds a cubic Bézier curve to a point.</summary>
    /// <param name="x1">The x of the first control point.</param>
    /// <param name="y1">The y of the first control point.</param>
    /// <param name="x2">The x of the second control point.</param>
    /// <param name="y2">The y of the second control point.</param>
    /// <param name="x">The x of the end point.</param>
    /// <param name="y">The y of the end point.</param>
    /// <returns>This path.</returns>
    public PdfComponentPath CurveTo(float x1, float y1, float x2, float y2, float x, float y)
    {
        _segments.Add(new(PathSegmentKind.Curve, new(x, y), new(x1, y1), new(x2, y2)));
        return this;
    }

    /// <summary>Closes the current part of the path with a line back to its start.</summary>
    /// <returns>This path.</returns>
    public PdfComponentPath Close()
    {
        _segments.Add(new(PathSegmentKind.Close, default, default, default));
        return this;
    }

    /// <summary>Adds a rectangle as a closed part of the path.</summary>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The bottom edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>This path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PdfComponentPath Rectangle(float x, float y, float width, float height) =>
        MoveTo(x, y).LineTo(x + width, y).LineTo(x + width, y + height).LineTo(x, y + height).Close();

    /// <summary>Adds an ellipse as a closed part of the path, made of four curves.</summary>
    /// <param name="centerX">The x of the centre.</param>
    /// <param name="centerY">The y of the centre.</param>
    /// <param name="radiusX">The radius across.</param>
    /// <param name="radiusY">The radius down.</param>
    /// <returns>This path.</returns>
    public PdfComponentPath Ellipse(float centerX, float centerY, float radiusX, float radiusY)
    {
        // The control point distance that makes four cubic curves close to a circle.
        const float Kappa = 0.5522848F;
        var kx = radiusX * Kappa;
        var ky = radiusY * Kappa;
        _ = MoveTo(centerX + radiusX, centerY);
        _ = CurveTo(centerX + radiusX, centerY + ky, centerX + kx, centerY + radiusY, centerX, centerY + radiusY);
        _ = CurveTo(centerX - kx, centerY + radiusY, centerX - radiusX, centerY + ky, centerX - radiusX, centerY);
        _ = CurveTo(centerX - radiusX, centerY - ky, centerX - kx, centerY - radiusY, centerX, centerY - radiusY);
        _ = CurveTo(centerX + kx, centerY - radiusY, centerX + radiusX, centerY - ky, centerX + radiusX, centerY);
        return Close();
    }

    /// <summary>Makes a copy moved by an offset.</summary>
    /// <param name="dx">The move across.</param>
    /// <param name="dy">The move up.</param>
    /// <returns>The copy.</returns>
    internal PdfComponentPath Offset(float dx, float dy)
    {
        var copy = new PdfComponentPath();
        foreach (var segment in _segments)
        {
            copy._segments.Add(segment.Kind == PathSegmentKind.Close ? segment : new(segment.Kind, Move(segment.End, dx, dy), Move(segment.Control1, dx, dy), Move(segment.Control2, dx, dy)));
        }

        return copy;
    }

    /// <summary>Gets the lowest and highest y reached by the path.</summary>
    /// <param name="low">The lowest y.</param>
    /// <param name="high">The highest y.</param>
    internal void GetVerticalRange(out float low, out float high)
    {
        low = 0F;
        high = 0F;
        var any = false;
        var current = default(PdfPoint);
        var start = default(PdfPoint);
        foreach (var segment in _segments)
        {
            if (segment.Kind == PathSegmentKind.Close)
            {
                current = start;
                continue;
            }

            if (segment.Kind == PathSegmentKind.Move)
            {
                start = segment.End;
            }

            var bottom = segment.End.Y;
            var top = bottom;
            if (segment.Kind == PathSegmentKind.Curve)
            {
                var bounds = CurveBounds(current, segment);
                bottom = bounds.Bottom;
                top = bounds.Top;
            }

            low = any ? MathF.Min(low, bottom) : bottom;
            high = any ? MathF.Max(high, top) : top;
            current = segment.End;
            any = true;
        }
    }

    /// <summary>Measures a cubic using the same turning points as a page path.</summary>
    /// <param name="start">Where the curve begins.</param>
    /// <param name="curve">Its end and control points.</param>
    /// <returns>The curve's bounds.</returns>
    private static PdfRectangle CurveBounds(PdfPoint start, in PathSegment curve)
    {
        ReadOnlySpan<PdfPathSegment> segments =
        [
            new(PdfPathSegmentKind.MoveTo, start.X, start.Y, 0, 0, 0, 0),
            new(PdfPathSegmentKind.CurveTo, curve.Control1.X, curve.Control1.Y, curve.Control2.X, curve.Control2.Y, curve.End.X, curve.End.Y),
        ];
        return PathBounds.Measure(segments, Matrix3x2.Identity, 0);
    }

    /// <summary>Moves a point.</summary>
    /// <param name="point">The point.</param>
    /// <param name="dx">The move across.</param>
    /// <param name="dy">The move up.</param>
    /// <returns>The moved point.</returns>
    private static PdfPoint Move(PdfPoint point, float dx, float dy) => new(point.X + dx, point.Y + dy);
}
