// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>An image, such as a logo, in a header or footer. It keeps its aspect ratio and, like the rest of the band, is a pagination artifact.</summary>
/// <param name="Image">The image, added to the same document.</param>
[DebuggerDisplay("PdfPageBandImage: {Image.Width} x {Image.Height}")]
public sealed record PdfPageBandImage(PdfCreatedImage Image) : PdfPageBandItem
{
    /// <summary>Gets the height in points, or <see langword="null"/> to fill the band's height.</summary>
    public float? Height { get; init; }
}
