// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>The kind of a segment of an SVG path once it is read.</summary>
internal enum SvgSegmentKind
{
    /// <summary>Starts a new subpath at a point.</summary>
    Move = 0,

    /// <summary>A straight line to a point.</summary>
    Line = 1,

    /// <summary>A cubic Bezier curve to a point.</summary>
    Cubic = 2,

    /// <summary>Closes the subpath.</summary>
    Close = 3,
}
