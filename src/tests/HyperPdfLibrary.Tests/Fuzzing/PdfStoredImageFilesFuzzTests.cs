// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that stored-image export retains the coded bytes and describes the same pixels.</summary>
public sealed class PdfStoredImageFilesFuzzTests
{
    /// <summary>The first byte after a sequential single-page JBIG2 file header.</summary>
    private const int HeaderLength = 13;

    /// <summary>A packed row exactly one byte wide.</summary>
    private const int Columns = 8;

    /// <summary>Enough rows to exercise transitions across differently aligned code words.</summary>
    private const int Rows = 3;

    /// <summary>The bytes in one decoded RGBA pixel.</summary>
    private const int PixelChannels = 4;

    /// <summary>Global segments precede page segments after the single-page header.</summary>
    [Test]
    public void Jbig2HeaderPrecedesGlobalAndPageSegments() =>
        Gen.Select(FuzzInputs.Bytes, FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (globals, page, includeGlobals, includeParameters) =>
        {
            var dictionary = new PdfDictionary(null);
            if (includeGlobals || includeParameters)
            {
                var parameters = new PdfDictionary(null);
                if (includeGlobals)
                {
                    parameters.Set(KnownName.JBIG2Globals, PdfValue.FromStream(new(new(null), globals)));
                }

                dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
            }

            var image = new PdfImageObject { Dictionary = dictionary, Stream = new(dictionary, page) };
            var file = PdfStoredImageFiles.TryMakeJbig2(image)!;
            byte[] prefix = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A, 1];
            var segments = includeGlobals ? [.. globals, .. page] : page;
            return file.AsSpan().StartsWith(prefix) && BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(prefix.Length)) == 1
                && file.AsSpan(HeaderLength).SequenceEqual(segments) && PdfStoredImageFiles.TryMakeJbig2(new()) is null;
        });

    /// <summary>Both the standalone TIFF and the PNG fallback preserve each pixel under the PDF decode pair.</summary>
    [Test]
    public void FaxStripProducesTheSameBlackAndWhitePixels() =>
        Gen.Select(Gen.Byte.Array[1, Rows], Gen.Int[-1, 1], Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (rows, mode, align, eol, blackIsOne, invert) =>
        {
            var parameters = new PdfDictionary(null);
            parameters.Set(KnownName.K, PdfValue.FromInteger(mode));
            parameters.Set(KnownName.Columns, PdfValue.FromInteger(Columns));
            parameters.Set(KnownName.EncodedByteAlign, PdfValue.FromBoolean(align));
            parameters.Set(KnownName.EndOfLine, PdfValue.FromBoolean(eol));
            parameters.Set(KnownName.BlackIs1, PdfValue.FromBoolean(blackIsOne));
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
            dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.CCITTFaxDecode));
            dictionary.Set(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
            dictionary.Set(KnownName.Width, PdfValue.FromInteger(Columns));
            dictionary.Set(KnownName.Height, PdfValue.FromInteger(rows.Length));
            dictionary.Set(KnownName.BitsPerComponent, PdfValue.FromInteger(1));
            if (invert)
            {
                dictionary.Set(KnownName.Decode, PdfValue.FromArray(new(null, [PdfValue.FromInteger(1), PdfValue.FromInteger(0)])));
            }

            var coded = new ArrayBufferWriter<byte>();
            CcittFax.EncodePdf(rows, new(new(Columns, rows.Length), mode, eol, align, true, blackIsOne), coded, CancellationToken.None);
            var image = new PdfImageObject
            {
                Dictionary = dictionary,
                Width = Columns,
                Height = rows.Length,
                Filters = [KnownName.CCITTFaxDecode],
                Stream = new(dictionary, coded.WrittenSpan.ToArray()),
            };
            var page = MiniPdf.Build(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 8 1] >>");
            using var document = PdfDocumentReader.Open(page, null);
            var file = PdfImageExtraction.GetImage(image, PdfDocumentPageContent.GetPageContent(document, 0), 0);
            var tiff = mode < 0 ? !eol && !align : eol || (mode == 0 && align);
            return file is not null && file.Name == (tiff ? "page-1-image-1.tif" : "page-1-image-1.png") && SamePixels(file.Data, rows, invert);
        });

    /// <summary>Dimensions must come from the coding parameters or, for missing rows, the image height.</summary>
    [Test]
    public void InvalidDimensionsDoNotMakeATiff() =>
        Gen.Select(Gen.Int[-1, 1], Gen.Int[-1, 1]).Sample(static (width, height) =>
        {
            var parameters = new PdfDictionary(null);
            parameters.Set(KnownName.K, PdfValue.FromInteger(-1));
            parameters.Set(KnownName.Columns, PdfValue.FromInteger(width));
            parameters.Set(KnownName.Rows, PdfValue.FromInteger(height));
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
            var image = new PdfImageObject { Dictionary = dictionary, Stream = new(dictionary, []) };
            return (PdfStoredImageFiles.TryMakeCcittTiff(image) is not null) == (width > 0 && height > 0) && PdfStoredImageFiles.TryMakeCcittTiff(new()) is null;
        });

    /// <summary>Checks the grey levels of every packed row against the decoded RGBA samples.</summary>
    /// <param name="file">The extracted image file.</param>
    /// <param name="rows">The packed source samples.</param>
    /// <param name="invert">Whether to invert white and black.</param>
    /// <returns>Whether all source pixels are displayed as expected.</returns>
    private static bool SamePixels(byte[] file, ReadOnlySpan<byte> rows, bool invert)
    {
        var decoded = ImageDecoders.Load(file, CancellationToken.None);
        if (decoded.Size != new ImageSize(Columns, rows.Length))
        {
            return false;
        }

        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < Columns; x++)
            {
                var white = ((rows[y] >> (Columns - 1 - x)) & 1) != 0;
                var expected = white != invert ? byte.MaxValue : (byte)0;
                if (!decoded.Pixels.Span.Slice(((y * Columns) + x) * PixelChannels, PixelChannels).SequenceEqual([expected, expected, expected, byte.MaxValue]))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
