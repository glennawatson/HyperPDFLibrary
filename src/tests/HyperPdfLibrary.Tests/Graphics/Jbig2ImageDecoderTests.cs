// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Graphics;

/// <summary>
/// Tests the PDF side of JBIG2 images: the colour space, /Decode, image masks, /JBIG2Globals and display reduction applied
/// to the page HyperCodecs decodes. The expected rows come from HyperCodecs directly, so these tests check only the PDF mapping.
/// </summary>
public sealed class Jbig2ImageDecoderTests
{
    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>The largest byte.</summary>
    private const byte Full = 0xFF;

    /// <summary>The side of one reduced source block.</summary>
    private const int ReductionSide = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Verifies that a gray JBIG2 image is white where the page is white and black where it is black.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GrayImageFollowsThePage(CancellationToken cancellationToken)
    {
        var sample = Jbig2Samples.TextArith;
        var image = PdfImageDecoder.Decode(Image(sample, false, false), null, cancellationToken);

        await Assert.That(image is not null && GrayMatches(image, Rows(sample, cancellationToken), false)).IsTrue();
    }

    /// <summary>Verifies that a /Decode array of [1 0] inverts the image.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeArrayInverts(CancellationToken cancellationToken)
    {
        var sample = Jbig2Samples.HalftoneArith;
        var image = PdfImageDecoder.Decode(Image(sample, false, true), null, cancellationToken);

        await Assert.That(image is not null && GrayMatches(image, Rows(sample, cancellationToken), true)).IsTrue();
    }

    /// <summary>Verifies that reduced output averages the binary source while keeping an inverted /Decode array.</summary>
    /// <param name="inverted">Whether /Decode swaps black and white.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReducedGrayAveragesBinarySource(bool inverted, CancellationToken cancellationToken)
    {
        var sample = Jbig2Samples.TextArith;
        var image = DecodeReduced(Image(sample, false, inverted), cancellationToken);

        await Assert.That(ReducedMatches(image, Rows(sample, cancellationToken), sample, BytesPerPixel, inverted)).IsTrue();
    }

    /// <summary>Verifies that direct compact reduction keeps one gray byte per pixel for either simple decode direction.</summary>
    /// <param name="inverted">Whether /Decode swaps black and white.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompactReductionPreservesGraySamples(bool inverted, CancellationToken cancellationToken)
    {
        var sample = Jbig2Samples.TextArith;
        var image = PdfImageDecoder.DecodeCompact(Image(sample, false, inverted), 1, cancellationToken);

        await Assert.That(image is { IsGray: true } && ReducedMatches(image, Rows(sample, cancellationToken), sample, 1, inverted)).IsTrue();
    }

    /// <summary>Verifies that reduced stencil coverage paints the averaged black or white pixels /Decode selects.</summary>
    /// <param name="paintOnes">Whether the inverted decode paints white source bits.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReducedStencilAveragesCoverage(bool paintOnes, CancellationToken cancellationToken)
    {
        var sample = Jbig2Samples.TextArith;
        var image = DecodeReduced(Image(sample, true, paintOnes), cancellationToken);

        // Coverage is the share of painted pixels: white ones when /Decode is [1 0], black ones otherwise.
        await Assert.That(image.IsStencilMask && ReducedMatches(image, Rows(sample, cancellationToken), sample, 1, !paintOnes)).IsTrue();
    }

    /// <summary>Verifies that a JBIG2 image mask paints where the page is black.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ImageMaskPaintsBlackPixels(CancellationToken cancellationToken)
    {
        var sample = Jbig2Samples.GenericMmr;
        var image = PdfImageDecoder.Decode(Image(sample, true, false), null, cancellationToken);

        await Assert.That(image is { IsStencilMask: true } && CoverageMatches(image, Rows(sample, cancellationToken))).IsTrue();
    }

    /// <summary>Verifies that global segments come from the /JBIG2Globals stream in the decode parameters.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GlobalsComeFromDecodeParameters(CancellationToken cancellationToken)
    {
        var sample = Jbig2Samples.SymbolsGlobalsRefinementAggregate;
        var image = PdfImageDecoder.Decode(Image(sample, false, false), null, cancellationToken);

        await Assert.That(image is not null && GrayMatches(image, Rows(sample, cancellationToken), false)).IsTrue();
    }

    /// <summary>Verifies that data that is not JBIG2 gives no image rather than an exception.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DamagedDataGivesNoImage(CancellationToken cancellationToken)
    {
        var sample = Jbig2Samples.TextArith with { Data = [Full, Full, Full, Full, Full, Full, Full, Full, Full, Full, Full, Full], Globals = [] };
        var image = PdfImageDecoder.Decode(Image(sample, false, false), null, cancellationToken);

        await Assert.That(image).IsNull();
    }

    /// <summary>Builds a JBIG2 image XObject for a sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="mask">Whether the image is an image mask.</param>
    /// <param name="invert">Whether the /Decode array inverts the samples.</param>
    /// <returns>The image stream.</returns>
    internal static PdfStream Image(Jbig2Sample sample, bool mask, bool invert)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Add(KnownName.Width, PdfValue.FromInteger(sample.Width));
        dictionary.Add(KnownName.Height, PdfValue.FromInteger(sample.Height));
        dictionary.Add(KnownName.Filter, PdfValue.FromName(KnownName.JBIG2Decode));
        if (mask)
        {
            dictionary.Add(KnownName.ImageMask, PdfValue.FromBoolean(true));
        }
        else
        {
            dictionary.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(1));
            dictionary.Add(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
        }

        if (invert)
        {
            dictionary.Add(KnownName.Decode, PdfValue.FromArray(PdfArray.FromNumbers(null, [1, 0])));
        }

        if (sample.Globals.Length > 0)
        {
            var parameters = new PdfDictionary(null);
            parameters.Add(KnownName.JBIG2Globals, PdfValue.FromStream(new(new PdfDictionary(null), sample.Globals)));
            dictionary.Add(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
        }

        return new(dictionary, sample.Data);
    }

    /// <summary>Decodes a sample's rows with HyperCodecs alone, in the compatible mode the PDF reader uses.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed rows, 1 for white.</returns>
    internal static byte[] Rows(Jbig2Sample sample, CancellationToken cancellationToken)
    {
        var size = new ImageSize(sample.Width, sample.Height);
        var rows = new byte[size.BilevelByteCount];
        Jbig2Images.DecodeEmbeddedBilevel(sample.Data, sample.Globals, size, rows, Jbig2PdfReadMode.Compatible, cancellationToken);
        return rows;
    }

    /// <summary>Decodes an image stream at half size the way the renderer asks for a scan shown smaller.</summary>
    /// <param name="stream">The image stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The reduced image.</returns>
    internal static PdfImageData DecodeReduced(PdfStream stream, CancellationToken cancellationToken)
    {
        var header = ImageHeader.FromXObject(stream.Dictionary)!.Value;
        var buffer = default(PooledBuffer);
        var pools = new ScratchPools();
        try
        {
            _ = stream.Decode(ref buffer, cancellationToken);
            return Jbig2ImageDecoder.Decode(header, buffer.WrittenSpan, stream.Dictionary.GetDictionary(KnownName.DecodeParms), 1, pools, cancellationToken);
        }
        finally
        {
            buffer.Dispose();
            pools.Close();
        }
    }

    /// <summary>Checks each reduced pixel against the average of its packed source block.</summary>
    /// <param name="image">The reduced image.</param>
    /// <param name="rows">The packed source rows, 1 for white.</param>
    /// <param name="sample">The source sample.</param>
    /// <param name="pixelBytes">The bytes of one output pixel; the first is checked.</param>
    /// <param name="inverted">Whether the output counts black rather than white.</param>
    /// <returns>Whether every pixel matches.</returns>
    internal static bool ReducedMatches(PdfImageData image, byte[] rows, Jbig2Sample sample, int pixelBytes, bool inverted)
    {
        if (image.Width != (sample.Width + 1) / ReductionSide || image.Height != (sample.Height + 1) / ReductionSide)
        {
            return false;
        }

        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image.Pixels[((y * image.Width) + x) * pixelBytes] != ExpectedGray(rows, sample, x, y, inverted))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Averages one source block independently of the image decoder.</summary>
    /// <param name="rows">The packed source rows.</param>
    /// <param name="sample">The source sample.</param>
    /// <param name="x">The reduced column.</param>
    /// <param name="y">The reduced row.</param>
    /// <param name="inverted">Whether the output is inverted.</param>
    /// <returns>The expected gray sample.</returns>
    private static byte ExpectedGray(byte[] rows, Jbig2Sample sample, int x, int y, bool inverted)
    {
        var white = 0;
        var count = 0;
        for (var sourceY = y * ReductionSide; sourceY < Math.Min((y + 1) * ReductionSide, sample.Height); sourceY++)
        {
            for (var sourceX = x * ReductionSide; sourceX < Math.Min((x + 1) * ReductionSide, sample.Width); sourceX++)
            {
                white += Bit(rows, sample.Width, sourceX, sourceY);
                count++;
            }
        }

        var expected = (byte)(white * Full / count);
        return inverted ? (byte)(Full - expected) : expected;
    }

    /// <summary>Reads one packed bit, most significant first.</summary>
    /// <param name="rows">The packed rows.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The bit.</returns>
    private static int Bit(byte[] rows, int width, int x, int y) =>
        (rows[(y * ((width + ByteBits - 1) / ByteBits)) + (x / ByteBits)] >> (ByteBits - 1 - (x % ByteBits))) & 1;

    /// <summary>Checks that every BGRA pixel is white or black as the rows say.</summary>
    /// <param name="image">The image.</param>
    /// <param name="rows">The rows, 1 for white.</param>
    /// <param name="inverted">Whether the image is inverted.</param>
    /// <returns><see langword="true"/> when every pixel matches.</returns>
    private static bool GrayMatches(PdfImageData image, byte[] rows, bool inverted)
    {
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var white = Bit(rows, image.Width, x, y) != 0;
                if (image.Pixels[((y * image.Width) + x) * BytesPerPixel] != (white != inverted ? Full : (byte)0))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks that a mask covers exactly the black pixels.</summary>
    /// <param name="image">The mask.</param>
    /// <param name="rows">The rows, 1 for white.</param>
    /// <returns><see langword="true"/> when every pixel matches.</returns>
    private static bool CoverageMatches(PdfImageData image, byte[] rows)
    {
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var black = Bit(rows, image.Width, x, y) == 0;
                if (image.Pixels[(y * image.Width) + x] != (black ? Full : (byte)0))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
