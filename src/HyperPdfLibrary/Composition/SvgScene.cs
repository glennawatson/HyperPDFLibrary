// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>A whole SVG read: its size, how its user space maps onto that size, and what it draws in order.</summary>
/// <param name="Width">The width in points.</param>
/// <param name="Height">The height in points.</param>
/// <param name="ViewTransform">The transform from the root's user space to the picture's box, with y going down from the top.</param>
/// <param name="ViewClip">Whether content outside the view box is cut off, as when the view box is sliced.</param>
/// <param name="Items">What it draws, in painting order.</param>
[DebuggerDisplay("SvgScene: {Width} x {Height}, {Items.Count} items")]
internal sealed record SvgScene(float Width, float Height, Matrix3x2 ViewTransform, bool ViewClip, List<SvgItem> Items);
