// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Export;

/// <summary>Creates tagged and untagged pages with known text, a table, a list and a link for export properties.</summary>
internal static class SemanticExportDocument
{
    /// <summary>The height in points, large enough to keep the list and table together.</summary>
    private const int PageHeight = 500;

    /// <summary>Composes the two pages and opens them ready for export.</summary>
    /// <param name="tagged">Whether the document includes a structure tree.</param>
    /// <param name="label">The generated text to locate in every export.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>The open document, owned by the caller.</returns>
    internal static PdfDocument Create(bool tagged, string label, CancellationToken cancellationToken)
    {
        var creator = CompositionKit.CreateCreator(tagged);
        PdfBlock[] blocks =
        [
            PdfParagraph.Heading(1, label),
            PdfParagraph.Of("Fish & chips <fresh>"),
            PdfList.Bulleted("Fruit", "Tea"),
            PdfParagraph.Of(PdfHyperlink.To(PdfLinkTarget.ToUri("https://example.org/?a=1&b=2"), "Market")),
            new PdfGrid(
                [PdfGridColumn.Star(1), PdfGridColumn.Star(1)],
                [new([PdfGridCell.Of("Item"), PdfGridCell.Of("Price")]), new([PdfGridCell.Of(label), PdfGridCell.Of("1,234.50")])]) { HeaderRows = 1 },
            PdfPageBreak.Instance,
            PdfParagraph.Of($"Closing {label}."),
        ];
        var section = new PdfSection(blocks) { Setup = CompositionKit.CreateSetup(PageHeight), Header = PdfRunningContent.Of(PdfParagraph.Of("Running header")) };
        _ = PdfComposer.Compose(creator, new(CompositionKit.CreateStyles(creator), [section]), null, cancellationToken);
        return PdfDocumentReader.Open(creator.ToArray(), null);
    }
}
