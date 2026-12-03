// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// A document part hierarchy (ISO 32000-2 14.12), which splits one file into parts such as one per invoice in a batch. Give it to
/// <see cref="PdfDocumentCreator.SetDocumentParts"/>. Writing parts does not claim PDF/VT conformance; that needs the whole
/// PDF/VT profile checked separately.
/// </summary>
/// <param name="Root">The top part, which holds every page.</param>
[DebuggerDisplay("PdfDocumentPartTree: level {RecordLevel}")]
public sealed record PdfDocumentPartTree(PdfDocumentPartItem Root)
{
    /// <summary>Gets the names of the levels, starting with the root's, such as Document, Batch and Recipient; empty for none.</summary>
    public IReadOnlyList<string> LevelNames { get; init; } = [];

    /// <summary>Gets the level whose parts are records, with the root at level 0.</summary>
    public int RecordLevel { get; init; }

    /// <summary>
    /// Makes the hierarchy for pages that were moved, removed or merged. A leaf's pages are mapped through the new index of each
    /// old page; a leaf whose pages were all removed is dropped, and so is one whose pages no longer form one run in order,
    /// because a part must hold consecutive pages. A part left with no children is dropped, so no node names a missing page.
    /// </summary>
    /// <param name="newIndexOfOldPage">For each old page, its new zero-based index, or -1 when it was removed.</param>
    /// <returns>The new hierarchy, or <see langword="null"/> when no part is left.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="newIndexOfOldPage"/> is <see langword="null"/>.</exception>
    public PdfDocumentPartTree? Remap(IReadOnlyList<int> newIndexOfOldPage)
    {
        ArgumentNullException.ThrowIfNull(newIndexOfOldPage);
        return Remap(Root, newIndexOfOldPage) is { } root ? this with { Root = root } : null;
    }

    /// <summary>Checks that the hierarchy can be written to a document of some pages.</summary>
    /// <param name="pageCount">The number of pages.</param>
    /// <exception cref="ArgumentException">A leaf has no valid page range, a part has no children, or the ranges overlap or go back.</exception>
    internal void Validate(int pageCount)
    {
        var next = 0;
        Validate(Root, pageCount, 0, ref next);
    }

    /// <summary>Maps one part.</summary>
    /// <param name="item">The part.</param>
    /// <param name="map">The new index of each old page.</param>
    /// <returns>The mapped part, or <see langword="null"/> when it is dropped.</returns>
    private static PdfDocumentPartItem? Remap(PdfDocumentPartItem item, IReadOnlyList<int> map)
    {
        if (item.IsLeaf)
        {
            return RemapLeaf(item, map);
        }

        var children = new List<PdfDocumentPartItem>(item.Children.Count);
        foreach (var child in item.Children)
        {
            if (Remap(child, map) is { } kept)
            {
                children.Add(kept);
            }
        }

        children.Sort(static (a, b) => GetFirst(a).CompareTo(GetFirst(b)));
        return children.Count == 0 ? null : item with { Children = children };
    }

    /// <summary>Maps a leaf part, which keeps its pages only when they stay one run.</summary>
    /// <param name="item">The leaf.</param>
    /// <param name="map">The new index of each old page.</param>
    /// <returns>The mapped leaf, or <see langword="null"/> when it is dropped.</returns>
    private static PdfDocumentPartItem? RemapLeaf(PdfDocumentPartItem item, IReadOnlyList<int> map)
    {
        var mapped = new List<int>();
        for (var page = Math.Max(0, item.FirstPage); page <= item.LastPage && page < map.Count; page++)
        {
            if (map[page] >= 0)
            {
                mapped.Add(map[page]);
            }
        }

        for (var i = 1; i < mapped.Count; i++)
        {
            if (mapped[i] != mapped[0] + i)
            {
                return null;
            }
        }

        return mapped.Count == 0 ? null : item with { FirstPage = mapped[0], LastPage = mapped[^1] };
    }

    /// <summary>Gets the first page a part holds.</summary>
    /// <param name="item">The part.</param>
    /// <returns>The zero-based page index.</returns>
    private static int GetFirst(PdfDocumentPartItem item) => item.IsLeaf ? item.FirstPage : GetFirst(item.Children[0]);

    /// <summary>Checks one part.</summary>
    /// <param name="item">The part.</param>
    /// <param name="pageCount">The number of pages.</param>
    /// <param name="depth">The part's level.</param>
    /// <param name="next">The first page the next leaf may start at.</param>
    /// <exception cref="ArgumentException">The part is not valid.</exception>
    private static void Validate(PdfDocumentPartItem item, int pageCount, int depth, ref int next)
    {
        if (depth > PdfLimits.MaxNesting)
        {
            throw new ArgumentException("The document part hierarchy is nested too deeply.");
        }

        if (item.IsLeaf)
        {
            if (item.FirstPage < next || item.LastPage < item.FirstPage || item.LastPage >= pageCount)
            {
                var range = $"pages {item.FirstPage + 1} to {item.LastPage + 1}";
                throw new ArgumentException($"A document part holds {range}, which is not a run of pages after the part before it in a document of {pageCount} pages.");
            }

            next = item.LastPage + 1;
            return;
        }

        foreach (var child in item.Children)
        {
            Validate(child, pageCount, depth + 1, ref next);
        }
    }
}
