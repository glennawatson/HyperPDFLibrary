// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>
/// Reads a document's tables as logical tables: a table that ends one page and one that starts the next are joined when their
/// columns line up, the repeated header rows are removed, and every cell keeps its page and bounds. Tables on one page are
/// never joined, and tables that look related but are not joined are noted.
/// </summary>
public static class PdfTableReader
{
    /// <summary>Reads the tables of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels reading between and within pages.</param>
    /// <returns>The tables and the notes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfTableReadResult Read(PdfDocument document, PdfTableReadOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var settings = options ?? PdfTableReadOptions.Default;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(settings.MaximumColumns, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(settings.MaximumRowSpan, nameof(options));
        var builder = new LogicalTableBuilder(settings);
        var pages = new PageWindow(document, null, (d, i, t) => ReadPage(d, i, settings, t));
        while (pages.MoveNext(cancellationToken))
        {
            var blocks = SemanticBlocks.Read(pages.Current, pages.Context);

            for (var i = 0; i < blocks.Count; i++)
            {
                if (blocks[i].Role == PdfSemanticRole.Table && InRegion(blocks[i], settings))
                {
                    builder.Add(new(blocks[i], pages.Current.PageIndex, i == 0, i == blocks.Count - 1, settings.MaximumColumns));
                }
            }
        }

        return builder.Finish();
    }

    /// <summary>Reads a page: its tags when it has them and the options allow, else its inferred layout.</summary>
    /// <param name="document">The document.</param>
    /// <param name="index">The page.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels reading the page.</param>
    /// <returns>The page's reading structure.</returns>
    private static PdfSemanticPage ReadPage(PdfDocument document, int index, PdfTableReadOptions options, CancellationToken cancellationToken) =>
        options.UseTags && PdfReadingStructure.ReadTagged(document, index, cancellationToken) is { Nodes.Count: > 0 } tagged
            ? tagged
            : PdfReadingStructure.InferLayout(document, index, options.Inference, cancellationToken);

    /// <summary>Determines whether a table meets the region the options read from.</summary>
    /// <param name="table">The table.</param>
    /// <param name="options">The options.</param>
    /// <returns><see langword="true"/> when it does, or when there is no region.</returns>
    private static bool InRegion(PdfSemanticNode table, PdfTableReadOptions options)
    {
        if (options.Region is not { } region)
        {
            return true;
        }

        var bounds = table.Bounds;
        return bounds.Left < region.Right && bounds.Right > region.Left && bounds.Top < region.Bottom && bounds.Bottom > region.Top;
    }
}
