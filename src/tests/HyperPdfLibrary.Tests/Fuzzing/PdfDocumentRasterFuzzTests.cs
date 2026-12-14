// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks raster reports against the image and optional drawing commands on a page.</summary>
public sealed class PdfDocumentRasterFuzzTests
{
    /// <summary>Painting a vector path changes the raster classification, independent of the PDF/R claim.</summary>
    [Test]
    public void RasterClassificationIsIndependentOfTheClaim() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (marked, vector, value) =>
        {
            var operators = vector ? $"{RasterPdfs.PaintImage} 0 0 1 1 re f" : RasterPdfs.PaintImage;
            using var document = PdfDocumentReader.Open(RasterPdfs.Page(operators, MiniPdf.Stream(RasterPdfs.CcittEntries, ((char)value).ToString()), marked), null);
            using var budget = FuzzInputs.Budget();
            var report = PdfDocumentRaster.GetRasterReport(document, budget.Token);
            return report.IsRasterOnly != vector && report.Pages.Single().HasVectorContent == vector && report.Claim is not null == marked
                && report.Pages[0].Images.Single().Width == RasterPdfs.ImageWidth;
        });
}
