// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>Lists a page's content blocks in reading order.</summary>
internal static class SemanticBlocks
{
    /// <summary>Lists a page's content blocks, looking inside groups but not inside other blocks, and leaving out furniture.</summary>
    /// <param name="page">The page.</param>
    /// <param name="context">Which nodes are furniture.</param>
    /// <returns>The blocks.</returns>
    internal static List<PdfSemanticNode> Read(PdfSemanticPage page, SemanticContext context)
    {
        var blocks = new List<PdfSemanticNode>();
        foreach (var node in page.Nodes)
        {
            Flatten(node, context, blocks);
        }

        return blocks;
    }

    /// <summary>Adds a node's blocks.</summary>
    /// <param name="node">The node.</param>
    /// <param name="context">Which nodes are furniture.</param>
    /// <param name="blocks">Receives the blocks.</param>
    private static void Flatten(PdfSemanticNode node, SemanticContext context, List<PdfSemanticNode> blocks)
    {
        if (context.Skips(node))
        {
            return;
        }

        if (node.Role == PdfSemanticRole.Group && node.Children.Count > 0)
        {
            foreach (var child in node.Children)
            {
                Flatten(child, context, blocks);
            }

            return;
        }

        if (node.Role == PdfSemanticRole.Table || node.Children.Count > 0 || !string.IsNullOrWhiteSpace(node.Text))
        {
            blocks.Add(node);
        }
    }
}
