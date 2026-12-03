// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// A solid rectangle in page coordinates: points from the bottom-left corner of the page, ignoring the margins. Parts
/// outside the page are cut off at the page edge.
/// </summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The bottom edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="Color">The fill colour.</param>
[DebuggerDisplay("PdfPageRectangle: ({X}, {Y}) {Width} x {Height}")]
public readonly record struct PdfPageRectangle(float X, float Y, float Width, float Height, PdfRgbColor Color);
