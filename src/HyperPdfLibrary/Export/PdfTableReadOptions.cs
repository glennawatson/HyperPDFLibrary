// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>How <see cref="PdfTableReader"/> finds tables and joins them across pages.</summary>
[DebuggerDisplay("PdfTableReadOptions: join {JoinAcrossPages}")]
public sealed record PdfTableReadOptions
{
    /// <summary>The default share of a table's width its columns may move by and still line up.</summary>
    private const float DefaultColumnTolerance = 0.02F;

    /// <summary>The default most columns read.</summary>
    private const int DefaultMaximumColumns = 1000;

    /// <summary>The default most rows a cell is read as spanning.</summary>
    private const int DefaultMaximumRowSpan = 1000;

    /// <summary>Gets the options with the defaults.</summary>
    public static PdfTableReadOptions Default { get; } = new();

    /// <summary>
    /// Gets the most columns a table is read as having; cells past it share the last one. The default is 1000. A file may claim
    /// spans of billions and the columns size arrays, so raise it only for files you trust.
    /// </summary>
    public int MaximumColumns { get; init; } = DefaultMaximumColumns;

    /// <summary>Gets the most rows a cell is read as spanning; the default is 1000.</summary>
    public int MaximumRowSpan { get; init; } = DefaultMaximumRowSpan;

    /// <summary>Gets a value indicating whether a table that ends a page joins one that starts the next when their columns line up.</summary>
    public bool JoinAcrossPages { get; init; } = true;

    /// <summary>Gets the share of a table's width its column edges may move by between pages and still line up.</summary>
    public float ColumnTolerance { get; init; } = DefaultColumnTolerance;

    /// <summary>
    /// Gets the part of each page to read tables from, in points from the top left, or <see langword="null"/> for the whole
    /// page. A table is read when its bounds meet the region.
    /// </summary>
    public PdfViewerRect? Region { get; init; }

    /// <summary>Gets the settings for inferring the layout of untagged pages.</summary>
    public PdfLayoutInference Inference { get; init; }

    /// <summary>Gets a value indicating whether the tagged structure is used when a page has one; otherwise the layout is always inferred.</summary>
    public bool UseTags { get; init; } = true;
}
