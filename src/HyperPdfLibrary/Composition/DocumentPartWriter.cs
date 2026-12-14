// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>Builds the document part hierarchy from the sections that name a <see cref="PdfSection.DocumentPart"/>.</summary>
internal static class DocumentPartWriter
{
    /// <summary>Gives the document its parts, when any section names one.</summary>
    /// <param name="creator">The document, with the composed pages added.</param>
    /// <param name="env">The layout.</param>
    /// <param name="pages">The composed pages.</param>
    /// <param name="pageIds">The objects of the composed pages.</param>
    internal static void Write(PdfDocumentCreator creator, LayoutEnv env, List<PagePlan> pages, List<PdfObjectId> pageIds)
    {
        var offset = creator.PageCount - pageIds.Count;
        var root = new Node(string.Empty);
        var depth = 0;
        Node? leaf = null;
        SectionInfo? owner = null;
        foreach (var page in pages)
        {
            if (page.Section.Section.DocumentPart is not { Path.Count: > 0 } part)
            {
                leaf = null;
                owner = null;
                continue;
            }

            if (!ReferenceEquals(owner, page.Section))
            {
                owner = page.Section;
                leaf = Find(root, part);
                depth = Math.Max(depth, part.Path.Count);
                leaf.Metadata = part.Metadata;
            }

            Required.Value(leaf).Pages.Add(offset + page.Number - 1);
        }

        if (root.Children.Count == 0)
        {
            return;
        }

        var levels = new List<string>(depth + 1) { "Document" };
        for (var level = 1; level <= depth; level++)
        {
            var names = env.Document.DocumentPartLevels;
            levels.Add(level - 1 < names.Count ? names[level - 1] : $"Level{level}");
        }

        var record = env.Document.DocumentPartRecordLevel is > 0 and var chosen ? Math.Min(chosen, depth) : depth;
        creator.SetDocumentParts(new(ToItem(root)) { LevelNames = levels, RecordLevel = record });
    }

    /// <summary>Finds the node for a part's path, making the nodes along it.</summary>
    /// <param name="root">The root node.</param>
    /// <param name="part">The part.</param>
    /// <returns>The deepest node.</returns>
    private static Node Find(Node root, PdfDocumentPartSpec part)
    {
        var node = root;
        foreach (var key in part.Path)
        {
            // Only the last child is joined, so a key that comes back after another part starts a new part.
            node = node.Children.Count > 0 && string.Equals(node.Children[^1].Key, key, StringComparison.Ordinal) ? node.Children[^1] : Add(node, key);
        }

        return node;
    }

    /// <summary>Adds a child node.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="key">The child's key.</param>
    /// <returns>The child.</returns>
    private static Node Add(Node parent, string key)
    {
        var child = new Node(key);
        parent.Children.Add(child);
        return child;
    }

    /// <summary>Turns a node into a part.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The part.</returns>
    private static PdfDocumentPartItem ToItem(Node node)
    {
        if (node.Children.Count == 0)
        {
            return PdfDocumentPartItem.Leaf(node.Pages[0], node.Pages[^1]) with { Metadata = node.Metadata };
        }

        var children = new List<PdfDocumentPartItem>(node.Children.Count);
        foreach (var child in node.Children)
        {
            children.Add(ToItem(child));
        }

        return new(children) { Metadata = node.Metadata };
    }

    /// <summary>A part as it is gathered from the pages.</summary>
    /// <param name="key">The part's key.</param>
    private sealed class Node(string key)
    {
        /// <summary>Gets the part's key.</summary>
        internal string Key { get; } = key;

        /// <summary>Gets the child parts.</summary>
        internal List<Node> Children { get; } = [];

        /// <summary>Gets the zero-based indexes of a leaf's pages.</summary>
        internal List<int> Pages { get; } = [];

        /// <summary>Gets or sets the part's metadata.</summary>
        internal IReadOnlyDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
