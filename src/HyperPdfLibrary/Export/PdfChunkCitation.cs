// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>Where part of a chunk's text came from.</summary>
/// <param name="Start">Where the part starts in the chunk's text.</param>
/// <param name="Length">The part's length.</param>
/// <param name="PageIndex">The zero based page it is on.</param>
/// <param name="Bounds">The block it came from on that page, in points from the top left.</param>
/// <param name="Origin">Whether the block came from tags, inferred layout or text recognition.</param>
[DebuggerDisplay("PdfChunkCitation: page {PageIndex}, [{Start}, +{Length}]")]
public readonly record struct PdfChunkCitation(int Start, int Length, int PageIndex, PdfViewerRect Bounds, PdfNodeOrigin Origin);
