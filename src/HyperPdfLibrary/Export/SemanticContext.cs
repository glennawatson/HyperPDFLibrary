// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>What a semantic writer writes: the options, and the nodes found to be page furniture.</summary>
/// <param name="Options">The options.</param>
/// <param name="Furniture">The nodes that repeat at the same place on neighbouring pages.</param>
[DebuggerDisplay("SemanticContext: {Furniture.Count} furniture nodes")]
internal sealed record SemanticContext(PdfSemanticExportOptions Options, HashSet<PdfSemanticNode> Furniture)
{
    /// <summary>Gets a value indicating whether page furniture is written.</summary>
    internal bool IncludeArtifacts => Options.IncludeArtifacts;

    /// <summary>Gets a value indicating whether pages start with anchors.</summary>
    internal bool IncludePageAnchors => Options.IncludePageAnchors;

    /// <summary>Gets a value indicating whether bounds are written.</summary>
    internal bool IncludeGeometry => Options.IncludeGeometry;

    /// <summary>Makes a context with no furniture found.</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The context.</returns>
    internal static SemanticContext Of(PdfSemanticExportOptions? options) => new(options ?? PdfSemanticExportOptions.Default, []);

    /// <summary>Determines whether a node is page furniture that is left out.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> to leave it out.</returns>
    internal bool Skips(PdfSemanticNode node) =>
        node.Role == PdfSemanticRole.Artifact || (!Options.IncludeArtifacts && (node.Pagination != PdfPaginationKind.None || Furniture.Contains(node)));
}
