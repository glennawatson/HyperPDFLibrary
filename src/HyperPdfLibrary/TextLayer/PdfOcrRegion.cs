// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.TextLayer;

/// <summary>
/// A part of a page that draws an image without usable text, handed to the host's text recogniser. The recogniser returns
/// words in pixels of this region: x from <see cref="Bounds"/>' left edge and y from its top, at <see cref="Scale"/> pixels per point.
/// </summary>
/// <param name="PageIndex">The zero based page.</param>
/// <param name="Bounds">The region on the page as it is shown, in points from the top left, rotation applied.</param>
/// <param name="Scale">The pixels per point.</param>
/// <param name="PixelWidth">The region's width in pixels.</param>
/// <param name="PixelHeight">The region's height in pixels.</param>
/// <param name="Pixels">
/// The region rendered as BGRA rows of <c>PixelWidth * 4</c> bytes, or empty when no renderer was given, in which case the
/// host reads the image itself.
/// </param>
[DebuggerDisplay("PdfOcrRegion: page {PageIndex}, {PixelWidth} x {PixelHeight}")]
public sealed record PdfOcrRegion(int PageIndex, PdfViewerRect Bounds, float Scale, int PixelWidth, int PixelHeight, ReadOnlyMemory<byte> Pixels);
