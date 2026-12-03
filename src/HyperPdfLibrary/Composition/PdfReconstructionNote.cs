// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Composition;

/// <summary>A note about content <see cref="PdfCompositionReader"/> could not turn into editable blocks.</summary>
/// <param name="PageIndex">The zero based page.</param>
/// <param name="Bounds">Where the content is on the page, in points from the top left.</param>
/// <param name="Role">What the content is.</param>
/// <param name="Origin">Whether it came from tags, inferred layout or text recognition.</param>
/// <param name="Message">What was done with it.</param>
[DebuggerDisplay("PdfReconstructionNote: page {PageIndex}, {Role}")]
public sealed record PdfReconstructionNote(int PageIndex, PdfViewerRect Bounds, PdfSemanticRole Role, PdfNodeOrigin Origin, string Message);
