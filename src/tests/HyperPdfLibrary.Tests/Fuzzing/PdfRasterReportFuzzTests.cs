// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Raster;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks raster-only decisions against page draws and the order of reported filters.</summary>
public sealed class PdfRasterReportFuzzTests
{
    /// <summary>Each page paints the scan twice.</summary>
    private const int PaintCount = 2;

    /// <summary>A generated page can have visible text, invisible text and a vector mark independently of the scan.</summary>
    [Test]
    public void RasterOnlyAllowsImagesAndInvisibleText() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (visible, invisible, vector, allowed, claimed) =>
        {
            var filter = allowed ? "DCTDecode" : "LZWDecode";
            var entries = $"/Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /{filter}";
            var content = RasterPdfs.PaintImage + RasterPdfs.PaintImage
                + (visible ? "BT /F1 1 Tf (V) Tj ET " : string.Empty) + (invisible ? "BT /F1 1 Tf 3 Tr (X) Tj ET " : string.Empty)
                + (vector ? "0 0 1 1 re f" : string.Empty);
            using var document = PdfDocumentReader.Open(RasterPdfs.Page(content, MiniPdf.Stream(entries, "A"), claimed), null);
            using var budget = FuzzInputs.Budget();
            var report = PdfDocumentRaster.GetRasterReport(document, budget.Token);
            var page = report.Pages.Single();
            var withoutCount = RasterReportBuilder.Build(document, false, budget.Token).Pages.Single();
            return page.IsReadable && page.Images.Count == PaintCount && page.HasVisibleText == visible && page.HasOcrText == invisible && page.HasVectorContent == vector
                && page.IsRasterOnly == (!vector && !visible) && report.IsRasterOnly == page.IsRasterOnly
                && page.UsesAllowedFilters == allowed && report.UsesAllowedFilters == allowed && report.FiltersSeen.SequenceEqual([filter])
                && (page.OcrCharCount > 0) == invisible && withoutCount.OcrCharCount == 0 && page.PageIndex == 0
                && report.GetNonRasterPages().SequenceEqual(page.IsRasterOnly ? [] : new[] { 0 })
                && report.Claim == (claimed ? RasterPdfs.Marker[1..] : null);
        });

    /// <summary>An empty report is not raster-only. Empty or unreadable pages are listed under their own indexes.</summary>
    [Test]
    public void MissingImagesAndUnreadablePagesCannotBeRasterOnly() => Gen.Int[0, FuzzInputs.MaximumTokens].Sample(static index =>
    {
        var empty = new PdfRasterReport(null, [], []);
        var image = new PdfRasterImage(1, 1, [], "DeviceGray", 1, 0, 0, false, true);
        var unreadable = new PdfRasterPage(index, false, [image], false, false, false, 0);
        var blank = unreadable with { PageIndex = index + 1, Images = [], IsReadable = true };
        var report = empty with { Pages = [unreadable, blank] };
        return !empty.IsRasterOnly && empty.UsesAllowedFilters && empty.GetNonRasterPages().Length == 0
            && report.UsesAllowedFilters && report.GetNonRasterPages().SequenceEqual([index, index + 1]);
    });
}
