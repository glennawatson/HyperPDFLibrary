// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.ImageFiles;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks image extraction from pages that reuse a single raster image.</summary>
public sealed class PdfImageExtractionFuzzTests
{
    /// <summary>Number of documents with independently generated colours.</summary>
    private const int Samples = 20;

    /// <summary>Inline grayscale and stencil images export as PNG, with stencil paint shown as black.</summary>
    [Test]
    public void InlineSamplesHaveTheExpectedLuminance() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, mask) =>
        {
            const int depth = 8;
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.W, PdfValue.FromInteger(1));
            dictionary.Set(KnownName.H, PdfValue.FromInteger(1));
            dictionary.Set(KnownName.BPC, PdfValue.FromInteger(mask ? 1 : depth));
            dictionary.Set(KnownName.CS, PdfValue.FromName(KnownName.DeviceGray));
            dictionary.Set(KnownName.IM, PdfValue.FromBoolean(mask));
            var image = new PdfImageObject { Dictionary = dictionary, IsInline = true, InlineData = [value] };
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var content = PdfDocumentPageContent.GetPageContent(document, 0);
            var result = PdfImageExtraction.GetImage(image, content, 0)!;
            var raster = PdfImageFiles.Decode(result.Data, CancellationToken.None);
            var stencilGray = (value & 0x80) == 0 ? (byte)0 : byte.MaxValue;
            var expected = mask ? stencilGray : value;
            return result.Name == "page-1-image-1.png" && RasterTestPixels.At(raster, 0, 0) == new RasterTestPixels.Pixel(expected, expected, expected, byte.MaxValue);
        });

    /// <summary>JPEG and JPEG 2000 bytes are extracted without decoding or re-encoding the image codec.</summary>
    [Test]
    public void StoredColourCodecsPreserveTheirCodestream() =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf(KnownName.DCT, KnownName.DCTDecode, KnownName.JPXDecode), Gen.Bool).Sample(static (bytes, filter, inline) =>
        {
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.Filter, PdfValue.FromName(filter));
            var image = new PdfImageObject { Dictionary = dictionary, IsInline = inline, InlineData = bytes, Stream = inline ? null : new(dictionary, bytes), Filters = [filter] };
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var file = PdfImageExtraction.GetImage(image, PdfDocumentPageContent.GetPageContent(document, 0), 0)!;
            return file.Name == (filter == KnownName.JPXDecode ? "page-1-image-1.jp2" : "page-1-image-1.jpg") && bytes.AsSpan().SequenceEqual(file.Data);
        });

    /// <summary>Both page and document extraction preserve the pixel colour; a document walk returns shared image data only once.</summary>
    /// <param name="cancellationToken">Cancels extraction and decoding.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task ExtractedPixelsAndSourcePageAgree(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).SampleAsync(
            async (red, green, blue) =>
            {
                var creator = new PdfDocumentCreator(new());
                byte[] pixels = [red, green, blue];
                var image = creator.AddRaster(new(PdfRasterFormat.Rgb24, 1, 1, pixels), PdfImageOptions.Default, cancellationToken);
                const int PageSize = 20;
                const int Pages = 2;
                for (var i = 0; i < Pages; i++)
                {
                    using var canvas = creator.BeginPage(PageSize, PageSize);
                    canvas.DrawImage(image, 0, 0, PageSize, PageSize);
                    _ = canvas.Finish();
                }

                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                var page = PdfImageExtraction.GetImages(document, 1).Single();
                var content = PdfDocumentPageContent.GetPageContent(document, 1);
                var single = PdfImageExtraction.GetImage(content.Objects.OfType<PdfImageObject>().Single(), content, 1)!;
                var all = await PdfImageExtraction.GetImagesAsync(document, cancellationToken).ToArrayAsync(cancellationToken);
                var larger = await PdfImageExtraction.GetImagesAsync(document, Pages, cancellationToken).ToArrayAsync(cancellationToken);
                var decoded = PdfImageFiles.Decode(page.Data, cancellationToken);
                await Assert.That(page.Name).IsEqualTo("page-2-image-1.png");
                await Assert.That(single.Data.AsSpan().SequenceEqual(page.Data)).IsTrue();
                await Assert.That(all.Single().PageIndex).IsEqualTo(0);
                await Assert.That(all[0].Kind).IsEqualTo(PdfExtractedFileKind.Image);
                await Assert.That(larger.Length).IsEqualTo(0);
                await Assert.That(RasterTestPixels.At(decoded, 0, 0)).IsEqualTo(new(red, green, blue, byte.MaxValue));
            },
            iter: Samples);

    /// <summary>
    /// An image drawn by a form is found; one with no size or an unknown filter is skipped; forms nested past the limit are not opened;
    /// stopping early ends the walk.
    /// </summary>
    /// <param name="cancellationToken">Cancels extraction and decoding.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task FormImagesAreFoundAndUnreadableImagesSkipped(CancellationToken cancellationToken) =>
        Gen.Byte.SampleAsync(
            async value =>
            {
                const int Nested = 10;
                const int FirstNested = 9;
                string[] objects =
                [
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 10 10] >>",
                    $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /XObject << /Fm 5 0 R /Bad 6 0 R /Odd 7 0 R /Deep {FirstNested} 0 R >> >> >>",
                    MiniPdf.Stream(string.Empty, "0 0 m 1 1 l S /Fm Do /Bad Do /Odd Do /Deep Do"),
                    MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject << /Im 8 0 R >> >>", "/Im Do"),
                    MiniPdf.Stream("/Type /XObject /Subtype /Image /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray", "00"),
                    MiniPdf.Stream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray /Filter /UnknownDecode", "00"),
                    MiniPdf.Stream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray /Filter /ASCIIHexDecode", $"{value:X2}>"),
                    .. Enumerable.Range(FirstNested, Nested).Select(static number => MiniPdf.Stream(
                        $"/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject << /Next {number + 1} 0 R /Im 8 0 R >> >>",
                        number == FirstNested + Nested - 1 ? "/Im Do" : "/Next Do")),
                ];
                using var document = PdfDocumentReader.Open(MiniPdf.Build(objects), null);
                var all = await PdfImageExtraction.GetImagesAsync(document, cancellationToken).ToArrayAsync(cancellationToken);
                var first = await PdfImageExtraction.GetImagesAsync(document, cancellationToken).Take(1).ToArrayAsync(cancellationToken);
                var content = PdfDocumentPageContent.GetPageContent(document, 0);
                var unreadable = content.Objects.OfType<PdfImageObject>().Select(image => PdfImageExtraction.GetImage(image, content, 0)).ToArray();
                var decoded = PdfImageFiles.Decode(all.Single().Data, cancellationToken);
                await Assert.That(first.Length).IsEqualTo(1);
                await Assert.That(unreadable.Length).IsEqualTo(1 + 1);
                await Assert.That(Array.TrueForAll(unreadable, static file => file is null)).IsTrue();
                await Assert.That(RasterTestPixels.At(decoded, 0, 0)).IsEqualTo(new(value, value, value, byte.MaxValue));
            },
            iter: Samples);
}
