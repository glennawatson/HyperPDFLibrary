// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>A solid strip that runs the full length of one page edge and reaches it exactly, whatever the margins.</summary>
/// <param name="Edge">The edge the strip touches.</param>
/// <param name="Size">How far the strip reaches into the page from the edge, in points.</param>
/// <param name="Color">The fill colour.</param>
[DebuggerDisplay("PdfEdgeBand: {Edge} {Size} pt")]
public readonly record struct PdfEdgeBand(PdfPageEdge Edge, float Size, PdfRgbColor Color);
