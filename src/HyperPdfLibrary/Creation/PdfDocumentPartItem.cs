// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// A node of a document part hierarchy: a part with child parts, or a leaf part that holds a run of pages. A leaf has page
/// numbers and no children; a part with children takes its pages from them.
/// </summary>
/// <param name="Children">The child parts, in page order; empty for a leaf.</param>
[DebuggerDisplay("PdfDocumentPartItem: {Children.Count} children, pages {FirstPage}..{LastPage}")]
public sealed record PdfDocumentPartItem(IReadOnlyList<PdfDocumentPartItem> Children)
{
    /// <summary>Gets the zero-based index of a leaf's first page, or -1 for a part with children.</summary>
    public int FirstPage { get; init; } = -1;

    /// <summary>Gets the zero-based index of a leaf's last page, or -1 for a part with children.</summary>
    public int LastPage { get; init; } = -1;

    /// <summary>Gets the part's metadata (<c>/DPM</c>) as names and text values; empty for none.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets a value indicating whether the part holds pages rather than other parts.</summary>
    public bool IsLeaf => Children.Count == 0;

    /// <summary>Makes a leaf part.</summary>
    /// <param name="firstPage">The zero-based index of its first page.</param>
    /// <param name="lastPage">The zero-based index of its last page.</param>
    /// <returns>The part.</returns>
    public static PdfDocumentPartItem Leaf(int firstPage, int lastPage) => new([]) { FirstPage = firstPage, LastPage = lastPage };

    /// <summary>Makes a part that holds other parts.</summary>
    /// <param name="children">The child parts.</param>
    /// <returns>The part.</returns>
    public static PdfDocumentPartItem Of(params PdfDocumentPartItem[] children) => new(children);
}
