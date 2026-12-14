// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Composition;

/// <summary>How <see cref="PdfCompositionReader"/> rebuilds a composition.</summary>
[DebuggerDisplay("PdfReconstructionOptions")]
public sealed record PdfReconstructionOptions
{
    /// <summary>The default most columns of a rebuilt table.</summary>
    private const int DefaultMaximumTableColumns = 1000;

    /// <summary>Gets the options with the defaults.</summary>
    public static PdfReconstructionOptions Default { get; } = new();

    /// <summary>
    /// Gets the most columns a rebuilt table has; cells past it share the last one. The default is 1000. A file may claim spans
    /// of billions and the columns size arrays, so raise it only for files you trust.
    /// </summary>
    public int MaximumTableColumns { get; init; } = DefaultMaximumTableColumns;

    /// <summary>
    /// Gets what supplies a block for a figure, such as an image the host extracted or redrew, or <see langword="null"/> to report
    /// figures without rebuilding them. A figure the function returns <see langword="null"/> for is reported too.
    /// </summary>
    public Func<PdfSemanticNode, PdfBlock?>? FigureFallback { get; init; }

    /// <summary>Gets a value indicating whether a table that ends a page and one that starts the next with as many columns become one grid.</summary>
    public bool JoinTablesAcrossPages { get; init; } = true;

    /// <summary>Gets the page setup of the rebuilt section, or <see langword="null"/> for the first page's size and default margins.</summary>
    public PdfPageSetup? Setup { get; init; }
}
