// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>How an SVG shape's outline is drawn.</summary>
/// <param name="Width">The line width in user units.</param>
/// <param name="Cap">The PDF line cap style: 0 butt, 1 round, 2 square.</param>
/// <param name="Join">The PDF line join style: 0 miter, 1 round, 2 bevel.</param>
/// <param name="MiterLimit">The miter limit.</param>
/// <param name="Dashes">The dash pattern, or empty for a solid line.</param>
/// <param name="DashOffset">How far into the dash pattern the line starts.</param>
[DebuggerDisplay("SvgStroke: {Width}")]
internal sealed record SvgStroke(float Width, int Cap, int Join, float MiterLimit, float[] Dashes, float DashOffset);
