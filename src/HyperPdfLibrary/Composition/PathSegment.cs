// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Drawing;

namespace HyperPdfLibrary.Composition;

/// <summary>One segment of a component path.</summary>
/// <param name="Kind">What the segment does.</param>
/// <param name="End">The point it goes to.</param>
/// <param name="Control1">The first control point of a curve.</param>
/// <param name="Control2">The second control point of a curve.</param>
[DebuggerDisplay("PathSegment: {Kind} {End}")]
internal readonly record struct PathSegment(PathSegmentKind Kind, PdfPoint End, PdfPoint Control1, PdfPoint Control2);
