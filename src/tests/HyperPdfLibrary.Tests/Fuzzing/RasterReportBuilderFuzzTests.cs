// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Raster;
using HyperPdfLibrary.Tests.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks recovery from unreadable pages separately from cancellation and host errors.</summary>
public sealed class RasterReportBuilderFuzzTests
{
    /// <summary>An unreadable page does not report any content from the page scanned immediately before it.</summary>
    [Test]
    public void SparsePageLookupDoesNotRepeatPreviousImages()
    {
        var pdf = RasterPdfs.Page(RasterPdfs.PaintImage, RasterPdfs.CcittEntries);
        Gen.Int[1, FuzzInputs.MaximumTokens].Sample(index =>
        {
            using var document = PdfDocumentReader.Open(pdf, null);
            var scanner = new RasterPageScanner(document);
            var first = RasterReportBuilder.ScanPage(document, scanner, 0, false);
            var missing = RasterReportBuilder.ScanPage(document, scanner, index, false);
            return first.Images.Count == 1 && !missing.IsReadable && missing.PageIndex == index && missing.Images.Count == 0
                && RasterReportBuilder.CountCharacters(document, index) == 0;
        });
    }

    /// <summary>The classifier recognises content and decoder failures but does not hide cancellation or I/O failures.</summary>
    [Test]
    public void ClassifiesOnlyContentReadFailures() => Gen.Byte.Sample(static value =>
    {
        var message = ((char)value).ToString();
        Exception[] handled =
        [
            new InvalidDataException(message), new PdfException(message), new ArgumentException(message), new InvalidOperationException(message),
            new NotSupportedException(message), new FormatException(message), new OverflowException(message),
        ];
        try
        {
            _ = ReadOnlySpan<byte>.Empty[value];
            return false;
        }
        catch (IndexOutOfRangeException indexError)
        {
            return RasterReportBuilder.IsReadFailure(indexError) && handled.All(RasterReportBuilder.IsReadFailure)
                && !RasterReportBuilder.IsReadFailure(new OperationCanceledException(message)) && !RasterReportBuilder.IsReadFailure(new IOException(message));
        }
    });
}
