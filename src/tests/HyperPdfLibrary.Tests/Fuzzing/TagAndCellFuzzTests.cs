// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Creation;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Builds generated headings, tag attributes and table cells.</summary>
public sealed class TagAndCellFuzzTests
{
    /// <summary>The deepest generated heading level.</summary>
    private const int DeepestHeading = 9;

    /// <summary>The largest generated enum value, past the last named one.</summary>
    private const int PastEnum = 8;

    /// <summary>The width of a generated image.</summary>
    private const int ImageWidth = 4;

    /// <summary>The tallest generated image.</summary>
    private const int TallestImage = 400;

    /// <summary>The page size.</summary>
    private const int Page = 150;

    /// <summary>The most rows of a generated table.</summary>
    private const int MostRows = 4;

    /// <summary>The widest span of a generated cell.</summary>
    private const int WidestSpan = 2;

    /// <summary>Headings of any depth are finished, with a role map where the tree has no PDF 2.0 namespace.</summary>
    [Test]
    public void DeepHeadingsAreAccepted() =>
        Gen.Select(Gen.Int[1, DeepestHeading].Array[1, MostRows], Gen.Bool).Sample(static (levels, pdf20) =>
        {
            var tree = new PdfTagTree(new PdfDocumentBuilder(), pdf20);
            foreach (var level in levels)
            {
                _ = tree.AddElement(tree.Root, $"H{level}");
            }

            return tree.Finish().IsValid;
        });

    /// <summary>A table scope or note type outside its list is refused.</summary>
    [Test]
    public void UnknownAttributeValuesAreRefused() =>
        Gen.Select(Gen.Int[0, PastEnum], Gen.Int[0, PastEnum]).Sample(static (scope, note) =>
        {
            var tree = new PdfTagTree(new PdfDocumentBuilder(), true);
            var options = PdfTagOptions.Default with { TableScope = (PdfTableScope)scope, NoteType = (PdfNoteType)note };
            var known = Enum.IsDefined((PdfTableScope)scope) && Enum.IsDefined((PdfNoteType)note);
            try
            {
                _ = tree.AddElement(tree.Root, "TH", options);
                _ = tree.AddElement(tree.Root, "FENote", options);
                return tree.Finish().IsValid && known;
            }
            catch (ArgumentOutOfRangeException)
            {
                return !known;
            }
        });

    /// <summary>Images of any height and tables whose every row has a spanning cell are laid out.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    [Test]
    public void SpannedTablesAndTallImagesAreLaidOut(CancellationToken cancellationToken)
    {
        var rows = Gen.Int[1, WidestSpan].Array[0, MostRows].Array[1, MostRows];
        Gen.Select(rows, Gen.Int[1, TallestImage], Gen.Enum<PdfFlowImageFit>(), Gen.Bool).Sample((spans, height, fit, interpolate) =>
        {
            var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
            var font = creator.EmbedFont(CreationTestKit.OpenFont());
            var samples = new byte[ImageWidth * height];
            var jpeg = CodecTestImages.Jpeg(samples, new(ImageWidth, height), 1, cancellationToken);
            var picture = new PdfFlowImage(creator.AddJpeg(jpeg, new() { Interpolate = interpolate }), "Picture") { Fit = fit };
            var table = new PdfFlowTable([.. spans.Select(row => new PdfTableRow([.. row.Select(span => new PdfTableCell(picture) { ColumnSpan = span })]))]) { HeaderRows = 0 };
            var options = new PdfFlowOptions(font) { PageWidth = Page, PageHeight = Page, Margin = ImageWidth };
            try
            {
                var pages = PdfTextFlow.Add(creator, [table], options, cancellationToken);
                using var reopened = PdfDocumentReader.Open(creator.ToArray(), null);
                return reopened.PageCount == pages;
            }
            catch (ArgumentException)
            {
                // Spanned rows alone may not establish enough columns for a span.
                return Array.Exists(spans, static row => row.Contains(WidestSpan));
            }
        });
    }
}
