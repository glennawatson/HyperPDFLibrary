// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>What fills or strokes an SVG shape.</summary>
internal enum SvgPaintKind
{
    /// <summary>Paints nothing.</summary>
    None = 0,

    /// <summary>A plain colour.</summary>
    Color = 1,

    /// <summary>A gradient.</summary>
    Gradient = 2,
}
