// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>A filled and stroked SVG shape.</summary>
/// <param name="Transform">The transform from the shape's user space to the root's user space.</param>
/// <param name="Clips">The clip paths that apply.</param>
/// <param name="FillOpacity">The fill's opacity.</param>
/// <param name="StrokeOpacity">The stroke's opacity.</param>
/// <param name="Segments">The shape's path.</param>
/// <param name="Fill">What fills the shape.</param>
/// <param name="EvenOdd">Whether the fill uses the even-odd rule.</param>
/// <param name="StrokePaint">What strokes the shape's outline.</param>
/// <param name="Stroke">How the outline is drawn.</param>
[DebuggerDisplay("SvgShape: {Segments.Count} segments")]
internal sealed record SvgShape(
    Matrix3x2 Transform,
    List<SvgClip> Clips,
    float FillOpacity,
    float StrokeOpacity,
    List<SvgSegment> Segments,
    SvgPaint Fill,
    bool EvenOdd,
    SvgPaint StrokePaint,
    SvgStroke Stroke) : SvgItem(Transform, Clips, FillOpacity, StrokeOpacity);
