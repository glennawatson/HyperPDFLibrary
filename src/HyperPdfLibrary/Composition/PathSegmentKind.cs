// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>What a segment of a component path does.</summary>
internal enum PathSegmentKind
{
    /// <summary>Starts a new part at a point.</summary>
    Move = 0,

    /// <summary>A straight line to a point.</summary>
    Line = 1,

    /// <summary>A cubic Bézier curve to a point.</summary>
    Curve = 2,

    /// <summary>Closes the part.</summary>
    Close = 3,
}
