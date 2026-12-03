// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>
/// Finds running headers, footers and page numbers that the reader did not mark: short nodes near the top or bottom of a page
/// whose text, with numbers ignored, repeats at the same place on the page before or after.
/// </summary>
internal static class SemanticFurniture
{
    /// <summary>The share of the page height, at the top and at the bottom, that furniture can be in.</summary>
    private const float Band = 0.12F;

    /// <summary>How far apart, in points, the same furniture may sit on two pages.</summary>
    private const float Slack = 6F;

    /// <summary>The most characters furniture has.</summary>
    private const int LongestText = 120;

    /// <summary>Finds a page's furniture.</summary>
    /// <param name="page">The page.</param>
    /// <param name="previous">The page before, or <see langword="null"/>.</param>
    /// <param name="next">The page after, or <see langword="null"/>.</param>
    /// <returns>The furniture nodes; empty for a tagged page, whose furniture is marked.</returns>
    internal static HashSet<PdfSemanticNode> Find(PdfSemanticPage page, PdfSemanticPage? previous, PdfSemanticPage? next)
    {
        var found = new HashSet<PdfSemanticNode>();
        if (page.Origin == PdfNodeOrigin.Tagged || (previous is null && next is null))
        {
            return found;
        }

        var neighbours = new List<(string Text, float Top)>();
        AddCandidates(previous, neighbours, null);
        AddCandidates(next, neighbours, null);
        var mine = new List<(string Text, float Top)>();
        var nodes = new List<PdfSemanticNode>();
        AddCandidates(page, mine, nodes);
        for (var i = 0; i < mine.Count; i++)
        {
            var (text, top) = mine[i];
            if (neighbours.Exists(n => n.Text == text && Math.Abs(n.Top - top) <= Slack))
            {
                _ = found.Add(nodes[i]);
            }
        }

        return found;
    }

    /// <summary>Adds the nodes of a page that sit in the top or bottom band and are short.</summary>
    /// <param name="page">The page, or <see langword="null"/>.</param>
    /// <param name="candidates">Receives each node's text, numbers ignored, and its top.</param>
    /// <param name="nodes">Receives the nodes, or <see langword="null"/>.</param>
    private static void AddCandidates(PdfSemanticPage? page, List<(string Text, float Top)> candidates, List<PdfSemanticNode>? nodes)
    {
        if (page?.Content is not { Height: > 0F } content)
        {
            return;
        }

        foreach (var node in page.Nodes)
        {
            var bounds = node.Bounds;
            var inBand = bounds.Bottom <= content.Height * Band || bounds.Top >= content.Height * (1F - Band);
            var text = node.Text;
            if (!inBand || text.Length is 0 or > LongestText)
            {
                continue;
            }

            candidates.Add((Normalise(text), bounds.Top));
            nodes?.Add(node);
        }
    }

    /// <summary>Makes furniture text comparable across pages: each run of digits becomes one <c>#</c>, and spacing is dropped.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The normalised text.</returns>
    private static string Normalise(string text)
    {
        var normalised = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                continue;
            }

            if (!char.IsAsciiDigit(c))
            {
                _ = normalised.Append(char.ToLowerInvariant(c));
            }
            else if (normalised.Length == 0 || normalised[^1] != '#')
            {
                _ = normalised.Append('#');
            }
        }

        return normalised.ToString();
    }
}
