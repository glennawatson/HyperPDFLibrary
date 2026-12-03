// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>One segment of an SVG path, in the user space of its element.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Control1">The first control point of a curve.</param>
/// <param name="Control2">The second control point of a curve.</param>
/// <param name="End">The point the segment ends at.</param>
[DebuggerDisplay("SvgSegment: {Kind} to {End}")]
internal readonly record struct SvgSegment(SvgSegmentKind Kind, Vector2 Control1, Vector2 Control2, Vector2 End);
