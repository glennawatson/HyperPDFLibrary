// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Rebuilds an editable composition from a document's reading structure, tagged or inferred: headings, paragraphs with links,
/// nested lists and grids with merged cells, in reading order, so a report can be changed and composed again. It is content
/// first: text and structure are kept, but fonts, colours and exact positions are not, and nothing the structure does not
/// hold is made up. Figures, form fields and other content that cannot be rebuilt are reported, and figures can be given a
/// stand-in block by the host. A paragraph or table that runs over a page end is rebuilt whole.
/// </summary>
public static class PdfCompositionReader
{
    /// <summary>Rebuilds a composition from a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="styles">The styles of the rebuilt composition; headings take its heading styles.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels reading between and within pages.</param>
    /// <returns>The composition and the notes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="styles"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfReconstructionResult Read(PdfDocument document, PdfStyleSheet styles, PdfReconstructionOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(styles);
        var settings = options ?? PdfReconstructionOptions.Default;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(settings.MaximumTableColumns, nameof(options));
        var builder = new CompositionBuilder(settings);
        var pages = new PageWindow(document, null, PdfReadingStructure.Read);
        var setup = settings.Setup;
        while (pages.MoveNext(cancellationToken))
        {
            var page = pages.Current;

            // Pages read without text recognition always have content, sized as the page, which reading never leaves empty.
            var content = Required.Value(page.Content);
            setup ??= new() { Size = new(content.Width, content.Height) };
            var blocks = SemanticBlocks.Read(page, pages.Context);
            for (var i = 0; i < blocks.Count; i++)
            {
                builder.Add(blocks[i], page.PageIndex, i == 0, i == blocks.Count - 1);
            }
        }

        builder.Finish();
        var section = new PdfSection(builder.Blocks) { Setup = setup ?? new() };
        return new(new(styles, [section]), builder.Notes);
    }
}
