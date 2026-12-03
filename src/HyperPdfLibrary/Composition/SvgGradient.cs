// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>An SVG linear or radial gradient.</summary>
/// <param name="Radial">Whether the gradient is radial.</param>
/// <param name="Coordinates">The gradient's points: x1, y1, x2, y2 for a linear gradient, or cx, cy, r, fx, fy for a radial one.</param>
/// <param name="BoundingBoxUnits">Whether the coordinates are fractions of the shape's bounding box.</param>
/// <param name="Transform">The gradient's own transform.</param>
/// <param name="Stops">The stops, in order.</param>
[DebuggerDisplay("SvgGradient: radial {Radial}, {Stops.Count} stops")]
internal sealed record SvgGradient(bool Radial, float[] Coordinates, bool BoundingBoxUnits, Matrix3x2 Transform, List<SvgStop> Stops);
