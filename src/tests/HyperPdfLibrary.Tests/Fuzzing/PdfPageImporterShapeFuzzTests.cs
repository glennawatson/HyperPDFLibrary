// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which annotations a copied page keeps, for unusual pages and filters.</summary>
public sealed class PdfPageImporterShapeFuzzTests
{
    /// <summary>The number of generated copies.</summary>
    private const int Samples = 64;

    /// <summary>A filter value no name stands for.</summary>
    private const int UnknownFilter = 99;

    /// <summary>The page's annotations: a link in place, a widget and a popup by reference.</summary>
    private const int Annotations = 3;

    /// <summary>A copy keeps every annotation, only the widgets or none, whether it carries structures or not.</summary>
    [Test]
    public void CopiesKeepTheFilteredAnnotations() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.OneOf(Gen.Enum<PdfAnnotationFilter>(), Gen.Const((PdfAnnotationFilter)UnknownFilter)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (filter, resources, carry) =>
            {
                using var source = PdfDocumentReader.Open(Build(resources), null);
                var page = PdfDocumentPages.GetPage(source, 0);
                var target = new PdfDocumentBuilder();
                if (carry)
                {
                    new PdfPageImporter(target, source, true).ImportPages([page], null);
                }
                else
                {
                    var importer = new PdfPageImporter(target, source);
                    _ = importer.ImportPage(page, filter);
                    if (importer.Objects.MappedCount == 0)
                    {
                        return false;
                    }
                }

                using var copy = PdfDocumentReader.Open(target.ToArray(), null);
                var kept = PdfDocumentPages.GetPage(copy, 0);
                var count = kept.Dictionary.GetArray(KnownName.Annots)?.Count ?? 0;
                var expected = filter switch
                {
                    PdfAnnotationFilter.All => Annotations,
                    PdfAnnotationFilter.WidgetsOnly => 1,
                    _ => 0,
                };
                return count == (carry ? Annotations : expected) && kept.Resources is not null;
            },
            iter: Samples);

    /// <summary>A page with trap networks keeps only the networks the filter allows.</summary>
    [Test]
    public void TrapNetworkPagesCopy() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<PdfAnnotationFilter>())),
            Gen.Const(shape.Flag()))).Sample(
            static (filter, two) =>
            {
                using var source = PdfDocumentReader.Open(TrapNetworkPdf.Build(TrapNetworkPdf.Versioned with { TwoNetworks = two }), null);
                var target = new PdfDocumentBuilder();
                _ = new PdfPageImporter(target, source).ImportPage(PdfDocumentPages.GetPage(source, 0), filter);
                using var copy = PdfDocumentReader.Open(target.ToArray(), null);
                var annotations = PdfDocumentPages.GetPage(copy, 0).Dictionary.GetArray(KnownName.Annots);
                return copy.PageCount == 1 && (filter == PdfAnnotationFilter.All) == annotations is { Count: > 0 };
            },
            iter: Samples);

    /// <summary>Builds a one page file with three annotations.</summary>
    /// <param name="resources">Whether the page names resources.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(bool resources)
    {
        var entry = resources ? " /Resources << >>" : string.Empty;
        return MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10]{entry} /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] >> 4 0 R 5 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /FT /Tx /T (field) >>",
            "<< /Type /Annot /Subtype /Popup /Rect [0 0 1 1] >>");
    }
}
