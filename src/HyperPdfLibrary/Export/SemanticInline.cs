// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>Reads the inline content of a node as text pieces, some of them links, in reading order.</summary>
internal static class SemanticInline
{
    /// <summary>The marks that close a phrase, which follow a link or styled run with no space before them.</summary>
    private const string ClosingPunctuation = ".,;:!?)]}";

    /// <summary>The URL schemes a written link may use; others, such as <c>javascript:</c>, are written as plain text.</summary>
    private static readonly HashSet<string> SafeSchemes = [with(StringComparer.OrdinalIgnoreCase), "http", "https", "mailto", "ftp"];

    /// <summary>Gets a node's inline content.</summary>
    /// <param name="node">The node.</param>
    /// <param name="omitLabel">Whether the caller emits its own list marker in place of the item's label.</param>
    /// <returns>The pieces.</returns>
    internal static List<InlinePiece> Read(PdfSemanticNode node, bool omitLabel = false)
    {
        var pieces = new List<InlinePiece>();
        Collect(node, pieces, omitLabel);

        // Separate pieces drawn as separate words, the way PdfSemanticNode joins its children's text.
        for (var i = 1; i < pieces.Count; i++)
        {
            var before = pieces[i - 1].Text;
            var text = pieces[i].Text;
            if (before.Length == 0 || text.Length == 0 || char.IsWhiteSpace(before[^1]) || char.IsWhiteSpace(text[0]) || ClosingPunctuation.Contains(text[0]))
            {
                continue;
            }

            pieces.Insert(i, new(" ", null));
            i++;
        }

        return pieces;
    }

    /// <summary>Gets a node's text without links, in reading order.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string PlainText(PdfSemanticNode node) => string.Concat(Read(node).ConvertAll(static p => p.Text));

    /// <summary>Determines whether a link's address is safe to write as a link.</summary>
    /// <param name="uri">The address.</param>
    /// <returns><see langword="true"/> for a web, mail or file transfer address, or one relative to the document.</returns>
    internal static bool IsSafe(string uri)
    {
        var colon = uri.IndexOf(':', StringComparison.Ordinal);
        var slash = uri.IndexOf('/', StringComparison.Ordinal);
        var relative = colon < 0 || (slash >= 0 && slash < colon);
        return relative ? !uri.TrimStart().StartsWith("//", StringComparison.Ordinal) : SafeSchemes.Contains(uri[..colon].Trim());
    }

    /// <summary>Gets a list item's body: its children without its label, which the writer's list marker replaces.</summary>
    /// <param name="item">The item.</param>
    /// <param name="inlineOnly">Whether the body is only inline content, so the item is written as one line.</param>
    /// <returns>The body.</returns>
    internal static List<PdfSemanticNode> GetItemBody(PdfSemanticNode item, out bool inlineOnly)
    {
        var body = new List<PdfSemanticNode>(item.Children.Count);
        inlineOnly = true;
        foreach (var child in item.Children)
        {
            if (child.Role == PdfSemanticRole.ListLabel)
            {
                continue;
            }

            body.Add(child);
            inlineOnly &= child.Role is PdfSemanticRole.Link or PdfSemanticRole.Inline;
        }

        return body;
    }

    /// <summary>Adds a node's inline content.</summary>
    /// <param name="node">The node.</param>
    /// <param name="pieces">Receives the pieces.</param>
    /// <param name="omitLabel">Whether to skip this item's label child.</param>
    private static void Collect(PdfSemanticNode node, List<InlinePiece> pieces, bool omitLabel = false)
    {
        if (node.ActualText is { } actual)
        {
            pieces.Add(new(actual, null));
            return;
        }

        if (node.Role is PdfSemanticRole.Figure or PdfSemanticRole.Formula)
        {
            pieces.Add(new(node.SpokenText, null));
            return;
        }

        if (node.Role == PdfSemanticRole.Link && node.LinkUri is { } uri)
        {
            var inner = new List<InlinePiece>();
            CollectContent(node, inner);
            pieces.Add(new(string.Concat(inner.ConvertAll(static p => p.Text)), uri));
            return;
        }

        CollectContent(node, pieces, omitLabel);
    }

    /// <summary>Adds a node's own text and its children's content, interleaved in the order of their glyphs.</summary>
    /// <param name="node">The node.</param>
    /// <param name="pieces">Receives the pieces.</param>
    /// <param name="omitLabel">Whether to skip this item's label child.</param>
    private static void CollectContent(PdfSemanticNode node, List<InlinePiece> pieces, bool omitLabel = false)
    {
        var children = node.Children;
        if (children.Count == 0)
        {
            pieces.Add(new(node.Text, null));
            return;
        }

        var own = node.Items.ToArray();
        Array.Sort(own);
        var used = 0;
        foreach (var child in children)
        {
            var start = FirstItem(child);
            var end = used;
            while (end < own.Length && own[end] < start)
            {
                end++;
            }

            AddOwn(node, own[used..end], pieces);
            used = end;
            if (!omitLabel || child.Role != PdfSemanticRole.ListLabel)
            {
                Collect(child, pieces);
            }
        }

        AddOwn(node, own[used..], pieces);
    }

    /// <summary>Adds the text of some of a node's own glyphs.</summary>
    /// <param name="node">The node.</param>
    /// <param name="glyphs">The glyphs.</param>
    /// <param name="pieces">Receives the piece.</param>
    private static void AddOwn(PdfSemanticNode node, int[] glyphs, List<InlinePiece> pieces)
    {
        if (glyphs.Length > 0 && node.GetGlyphText(glyphs) is { Length: > 0 } text)
        {
            pieces.Add(new(text, null));
        }
    }

    /// <summary>Finds the smallest item a node or its descendants hold.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The item, or <see cref="int.MaxValue"/> for none.</returns>
    private static int FirstItem(PdfSemanticNode node)
    {
        var items = new List<int>();
        node.CollectItems(items);
        var first = int.MaxValue;
        foreach (var item in items)
        {
            first = Math.Min(first, item);
        }

        return first;
    }
}
