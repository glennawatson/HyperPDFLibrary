// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>Something an SVG draws: a shape or a line of text, with everything it needs from the elements around it.</summary>
/// <param name="Transform">The transform from the item's user space to the root's user space.</param>
/// <param name="Clips">The clip paths that apply, each already in the root's user space.</param>
/// <param name="FillOpacity">The fill's opacity, with the opacity of every group it is in.</param>
/// <param name="StrokeOpacity">The stroke's opacity, with the opacity of every group it is in.</param>
[DebuggerDisplay("SvgItem")]
internal abstract record SvgItem(Matrix3x2 Transform, List<SvgClip> Clips, float FillOpacity, float StrokeOpacity);
