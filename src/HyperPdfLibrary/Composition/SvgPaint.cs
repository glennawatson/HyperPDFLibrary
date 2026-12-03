// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>What fills or strokes an SVG shape.</summary>
/// <param name="Kind">The kind of paint.</param>
/// <param name="Color">The colour, as red, green and blue from 0 to 1, for a colour.</param>
/// <param name="Gradient">The gradient, for a gradient.</param>
[DebuggerDisplay("SvgPaint: {Kind}")]
internal readonly record struct SvgPaint(SvgPaintKind Kind, Vector3 Color, SvgGradient? Gradient)
{
    /// <summary>Gets paint that paints nothing.</summary>
    internal static SvgPaint None => default;

    /// <summary>Gets black paint.</summary>
    internal static SvgPaint Black => new(SvgPaintKind.Color, Vector3.Zero, null);
}
