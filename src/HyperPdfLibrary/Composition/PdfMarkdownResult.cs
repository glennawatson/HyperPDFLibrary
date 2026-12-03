// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>The blocks Markdown converted into, and the notes about it.</summary>
/// <param name="Blocks">The blocks, in order.</param>
/// <param name="Diagnostics">A note for everything converted differently from what it asks.</param>
[DebuggerDisplay("PdfMarkdownResult: {Blocks.Count} blocks, {Diagnostics.Count} notes")]
public sealed record PdfMarkdownResult(IReadOnlyList<PdfBlock> Blocks, IReadOnlyList<PdfMarkdownDiagnostic> Diagnostics);
