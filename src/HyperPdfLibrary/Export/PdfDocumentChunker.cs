// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>
/// Splits a document's text into chunks for search indexes, a page at a time: each chunk knows the headings it is under, the
/// page and rectangle of every part of its text, its links, and whether each part came from tags, inferred layout or text
/// recognition. A paragraph that runs over a page end stays whole. No tokenizer or outside service is used; sizes are in
/// characters, and the same document and options always give the same chunks.
/// </summary>
public static class PdfDocumentChunker
{
    /// <summary>How far, in points, a paragraph's left edge may move between pages and still read as the same paragraph.</summary>
    private const float ContinuationSlack = 4F;

    /// <summary>Splits a document into chunks.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels chunking between and within pages.</param>
    /// <returns>The chunks, made as they are asked for.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive, or the overlap is negative or not less than half the size.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static IEnumerable<PdfTextChunk> Chunk(PdfDocument document, PdfChunkOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var settings = options ?? PdfChunkOptions.Default;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(settings.MaximumCharacters, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(settings.OverlapCharacters, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(settings.OverlapCharacters + settings.OverlapCharacters, settings.MaximumCharacters, nameof(options));
        return ChunkPages(document, settings, cancellationToken);
    }

    /// <summary>Reads the pages and makes the chunks.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels chunking.</param>
    /// <returns>The chunks.</returns>
    private static IEnumerable<PdfTextChunk> ChunkPages(PdfDocument document, PdfChunkOptions options, CancellationToken cancellationToken)
    {
        var builder = new ChunkBuilder(options);
        var pages = new PageWindow(document, new() { IncludeArtifacts = options.IncludeArtifacts }, PdfReadingStructure.Read);
        ChunkUnit? held = null;
        while (pages.MoveNext(cancellationToken))
        {
            var blocks = SemanticBlocks.Read(pages.Current, pages.Context);
            for (var i = 0; i < blocks.Count; i++)
            {
                held = AddBlock(builder, blocks[i], pages.Current.PageIndex, held, i == 0, i == blocks.Count - 1);
            }

            foreach (var chunk in builder.Take())
            {
                yield return chunk;
            }
        }

        if (held is not null)
        {
            builder.Add(held);
        }

        builder.Finish();
        foreach (var chunk in builder.Take())
        {
            yield return chunk;
        }
    }

    /// <summary>Adds a block, holding a page's last paragraph back in case the next page goes on with it.</summary>
    /// <param name="builder">The chunks.</param>
    /// <param name="block">The block.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="held">The previous page's last paragraph, held back, or <see langword="null"/>.</param>
    /// <param name="first">Whether the block is the first on its page.</param>
    /// <param name="last">Whether the block is the last on its page.</param>
    /// <returns>The paragraph to hold back now, or <see langword="null"/>.</returns>
    private static ChunkUnit? AddBlock(ChunkBuilder builder, PdfSemanticNode block, int pageIndex, ChunkUnit? held, bool first, bool last)
    {
        if (block.Role == PdfSemanticRole.Heading)
        {
            AddHeld(builder, held);
            builder.StartSection(Math.Max(block.Level, 1), SemanticInline.PlainText(block).Trim());
            return null;
        }

        var unit = new ChunkUnit(block, pageIndex);
        if (first && held is not null && unit.IsParagraph && held.EndsMidSentence && Math.Abs(held.Left - unit.Left) <= ContinuationSlack)
        {
            held.Continue(unit);
            unit = held;
        }
        else
        {
            AddHeld(builder, held);
        }

        if (last && unit.IsParagraph)
        {
            return unit;
        }

        builder.Add(unit);
        return null;
    }

    /// <summary>Adds a held paragraph, if there is one.</summary>
    /// <param name="builder">The chunks.</param>
    /// <param name="held">The paragraph, or <see langword="null"/>.</param>
    private static void AddHeld(ChunkBuilder builder, ChunkUnit? held)
    {
        if (held is not null)
        {
            builder.Add(held);
        }
    }
}
