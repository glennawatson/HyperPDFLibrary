// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the physical size, orientation and metadata of a page made from a single picture.</summary>
public sealed class PdfImageDocumentFuzzTests
{
    /// <summary>The default PDF page size cap, in points.</summary>
    private const int MaximumPoints = 14_400;

    /// <summary>The default 72-to-96 pixel size conversion.</summary>
    private const float PointsPerPixel = 0.75F;

    /// <summary>A picture wider than the default page size cap when drawn at natural size.</summary>
    private const int LargeSide = 28_800;

    /// <summary>Picture pages fill the media box without stretching, with the long side capped for large pictures.</summary>
    /// <param name="cancellationToken">Cancels encoding and reading.</param>
    [Test]
    public void ImageFillsAnAspectPreservingPage(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte[1, byte.MaxValue], Gen.Bool, Gen.Bool, Gen.Bool).Sample((side, portrait, large, named) =>
        {
            var extent = large ? LargeSide : side;
            var width = portrait ? 1 : extent;
            var height = portrait ? extent : 1;
            var pixels = new byte[extent];
            pixels.AsSpan().Fill(side);
            var raster = new PdfRasterImage(PdfRasterFormat.Gray8, width, height, pixels);
            var file = PdfRasterFiles.Encode(raster, PdfRasterFileFormat.Png, cancellationToken);
            var title = named ? $"Image {side}" : null;
            using var document = PdfDocumentReader.Open(PdfImageDocument.FromImageFile(file, title, cancellationToken), null);
            var page = PdfDocumentPages.GetPage(document, 0);
            var scale = MathF.Min(PointsPerPixel, (float)MaximumPoints / extent);
            return document.PageCount == 1 && MathF.Abs(page.Width - (width * scale)) < float.Epsilon && MathF.Abs(page.Height - (height * scale)) < float.Epsilon
                && PdfDocumentMetadata.GetInfo(document).Title == title;
        });
}
