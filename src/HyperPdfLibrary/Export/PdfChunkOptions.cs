// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Export;

/// <summary>How <see cref="PdfDocumentChunker"/> sizes and separates chunks.</summary>
[DebuggerDisplay("PdfChunkOptions: {MaximumCharacters} characters, {OverlapCharacters} overlap")]
public sealed record PdfChunkOptions
{
    /// <summary>The default largest chunk.</summary>
    private const int DefaultMaximum = 2000;

    /// <summary>The default overlap.</summary>
    private const int DefaultOverlap = 200;

    /// <summary>Gets the options with the defaults.</summary>
    public static PdfChunkOptions Default { get; } = new();

    /// <summary>Gets the most characters a chunk holds; longer blocks are split between words.</summary>
    public int MaximumCharacters { get; init; } = DefaultMaximum;

    /// <summary>
    /// Gets how many characters from the end of a chunk start the next one in the same section, rounded to a word boundary.
    /// It must be less than half of <see cref="MaximumCharacters"/>.
    /// </summary>
    public int OverlapCharacters { get; init; } = DefaultOverlap;

    /// <summary>Gets a value indicating whether each heading starts a new chunk, so a chunk never spans two sections.</summary>
    public bool BreakAtHeadings { get; init; } = true;

    /// <summary>Gets a value indicating whether page furniture, such as running headers and page numbers, is included.</summary>
    public bool IncludeArtifacts { get; init; }
}
