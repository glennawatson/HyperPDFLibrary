// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A composition rebuilt from a document, and notes on what could not be carried over.</summary>
/// <param name="Composition">The composition, one section holding the document's content in reading order.</param>
/// <param name="Notes">A note for each piece of content that was left as it was or reported instead of rebuilt.</param>
[DebuggerDisplay("PdfReconstructionResult: {Notes.Count} notes")]
public sealed record PdfReconstructionResult(PdfComposition Composition, IReadOnlyList<PdfReconstructionNote> Notes);
