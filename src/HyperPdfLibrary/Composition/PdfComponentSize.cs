// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>The size of a component, and the places it may be split across pages.</summary>
/// <param name="Width">The width in points.</param>
/// <param name="Height">The height in points.</param>
[DebuggerDisplay("PdfComponentSize: {Width} x {Height}")]
public sealed record PdfComponentSize(float Width, float Height)
{
    /// <summary>
    /// Gets the distances in points from the top of the component at which it may be split across pages, in increasing order;
    /// empty for a component that is never split. A drawing belongs to the piece its middle is in, so draw each piece separately.
    /// </summary>
    public IReadOnlyList<float> BreakPoints { get; init; } = [];
}
