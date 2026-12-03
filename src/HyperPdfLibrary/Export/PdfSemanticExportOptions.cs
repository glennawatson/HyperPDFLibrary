// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Export;

/// <summary>What <see cref="PdfSemanticExport"/> writes besides the document's content.</summary>
[DebuggerDisplay("PdfSemanticExportOptions: artifacts {IncludeArtifacts}, anchors {IncludePageAnchors}")]
public sealed record PdfSemanticExportOptions
{
    /// <summary>Gets the options with the defaults.</summary>
    public static PdfSemanticExportOptions Default { get; } = new();

    /// <summary>
    /// Gets a value indicating whether page furniture, such as running headers, footers and page numbers, is written.
    /// It is left out by default, since it repeats on every page.
    /// </summary>
    public bool IncludeArtifacts { get; init; }

    /// <summary>Gets a value indicating whether each page starts with an anchor named <c>page-N</c>, counted from 1.</summary>
    public bool IncludePageAnchors { get; init; } = true;

    /// <summary>Gets a value indicating whether the JSON model gives each node's bounds on its page.</summary>
    public bool IncludeGeometry { get; init; } = true;
}
