// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// The document part a section's pages belong to. Sections whose paths share a start share those parts, so a batch of invoices
/// can be one part per batch with one part per invoice inside it. The parts are written as a PDF 2.0 document part hierarchy
/// (ISO 32000-2 14.12) with the names in <see cref="PdfComposition.DocumentPartLevels"/>.
/// </summary>
/// <param name="Path">The key of the part at each level, from the top level down; keys at one level tell its parts apart.</param>
[DebuggerDisplay("PdfDocumentPartSpec: {Path.Count} levels")]
public sealed record PdfDocumentPartSpec(IReadOnlyList<string> Path)
{
    /// <summary>Gets the document part metadata (DPM) of the deepest part, as names and text values; empty for none.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Makes a part one level deep.</summary>
    /// <param name="key">The part's key.</param>
    /// <returns>The part.</returns>
    public static PdfDocumentPartSpec Of(string key) => new([key]);
}
