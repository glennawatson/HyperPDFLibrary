// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Raster;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the scanner's resource, optional-content and graphics-state boundaries.</summary>
public sealed class RasterPageScannerFuzzTests
{
    /// <summary>One more than the number of saved matrices the scanner retains.</summary>
    private const int OverflowDepth = 65;

    /// <summary>The point size of a one-inch side.</summary>
    private const int Inch = 72;

    /// <summary>The shared tree containing one page.</summary>
    private const string Pages = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";

    /// <summary>The form draws one image and the page draws another.</summary>
    private const int ExpectedImages = 2;

    /// <summary>Forms inherit page resources and restore the matrix when they return.</summary>
    /// <param name="matrix">The form's matrix entry.</param>
    /// <param name="scale">The effective horizontal scale.</param>
    [Test]
    [Arguments("", 1)]
    [Arguments("/Matrix [1 0]", 1)]
    [Arguments("/Matrix [1 0 0 1 /bad 0]", 1)]
    [Arguments("/Matrix [2 0 0 1 1 0]", 2)]
    public void FormsKeepTheirTransformLocal(string matrix, int scale) => Gen.Select(Gen.Int[1, FuzzInputs.MaximumTokens], Gen.Bool).Sample((width, local) =>
    {
        var resources = local ? "/Resources << >>" : string.Empty;
        var pdf = MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [8 0 R] /D << /BaseState /ON /OFF [8 0 R] >> >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents [null 4 0 R] /Resources << /XObject << /Fm 5 0 R /Im 6 0 R /Hidden 7 0 R /Unknown 9 0 R >> >> >>",
            MiniPdf.Stream(string.Empty, "/Hidden Do /Unknown Do /Missing Do /Fm Do /Im Do"),
            MiniPdf.Stream($"/Type /XObject /Subtype /Form {matrix} {resources}", "Q /Im Do"),
            MiniPdf.Stream(string.Create(CultureInfo.InvariantCulture, $"/Subtype /Image /Width {width} /Height 1"), "A"),
            MiniPdf.Stream("/Subtype /Image /OC 8 0 R /Width 1 /Height 1", "X"),
            "<< /Type /OCG /Name (Hidden) >>",
            MiniPdf.Stream("/Subtype /PS", string.Empty));
        var page = RasterPdfs.Report(pdf).Pages.Single();
        var first = page.Images[0];
        var last = page.Images[^1];
        return page.IsRasterOnly && page.Images.Count == ExpectedImages && first.Width == width && last.Width == width
            && Math.Abs(first.HorizontalDpi - ((float)width * Inch / scale)) < float.Epsilon && Math.Abs(last.HorizontalDpi - (width * Inch)) < float.Epsilon;
    });

    /// <summary>Excess saves are balanced and unmatched restores cannot pop the stream's starting state.</summary>
    [Test]
    public void ExcessSaveDepthDoesNotChangeLaterImages() => Gen.Int[OverflowDepth, FuzzInputs.MaximumTokens].Sample(static depth =>
    {
        var saves = string.Concat(Enumerable.Repeat("q ", depth));
        var restores = string.Concat(Enumerable.Repeat("Q ", depth + 1));
        var page = RasterPdfs.Report(RasterPdfs.Page($"{saves}0 0 0 0 0 0 cm {restores}{RasterPdfs.PaintImage}", RasterPdfs.CcittEntries)).Pages.Single();
        return page.Images.Count == 1 && Math.Abs(page.Images[0].HorizontalDpi - RasterPdfs.ExpectedDpi) < float.Epsilon;
    });

    /// <summary>Inline images work without resources, and out-of-table operators remain neutral.</summary>
    [Test]
    public void InlineImagesNeedNoPageResources() => Gen.Byte.Sample(static shade =>
    {
        var pdf = MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 50 50] /Contents 4 0 R >>",
            MiniPdf.Stream(string.Empty, $"q /Absent Do BI /W 1 /H 1 /CS /G /BPC 8 /F /AHx ID {shade:X2}> EI Q"));
        var image = RasterPdfs.Report(pdf).Pages.Single().Images.Single();
        return image.IsInline && image.ColorSpace == "DeviceGray" && !image.UsesAllowedFilters
            && RasterOperatorClasses.Classify((ContentOperator)(int.MaxValue - shade)) == RasterOperatorClass.Neutral;
    });

    /// <summary>A form that names itself is scanned once.</summary>
    [Test]
    public void AFormThatPaintsItselfIsScannedOnce() => Gen.Bool.Sample(static visible =>
    {
        var oc = visible ? "/OC 7 0 R" : string.Empty;
        var pdf = MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [7 0 R] /D << /BaseState /ON >> >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /XObject << /Fm 5 0 R /Im 6 0 R >> >> >>",
            MiniPdf.Stream(string.Empty, "/Fm Do"),
            MiniPdf.Stream($"/Subtype /Form {oc}", "/Im Do /Fm Do"),
            MiniPdf.Stream("/Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8", "A"),
            "<< /Type /OCG /Name (Visible) >>");
        return RasterPdfs.Report(pdf).Pages.Single().Images.Count == 1;
    });

    /// <summary>A chain of forms, each painting the next, stops at the configured depth.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ADeepChainOfFormsStopsAtTheDepthLimit()
    {
        const int image = 5;
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /XObject << /Fm 6 0 R >> >> >>",
            MiniPdf.Stream(string.Empty, "/Fm Do"),
            MiniPdf.Stream("/Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8", "A"),
        };
        for (var i = 0; i <= PdfReadLimits.MaxDrawDepth; i++)
        {
            // Each form names the object after its own.
            var next = objects.Count + 1;
            next++;
            objects.Add(MiniPdf.Stream(
                string.Create(CultureInfo.InvariantCulture, $"/Subtype /Form /Resources << /XObject << /Fm {next} 0 R /Im {image} 0 R >> >>"),
                "/Im Do /Fm Do"));
        }

        var report = RasterPdfs.Report(MiniPdf.Build([.. objects]));

        await Assert.That(report.Pages.Single().Images.Count).IsEqualTo(PdfReadLimits.MaxDrawDepth - 1);
    }
}
