// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Async;

/// <summary>Checks that the PDF image decoder hands its token to each codec, so a cancelled token stops decoding and a live one does not.</summary>
public sealed class DecoderCancellationTests
{
    /// <summary>The side of the test images.</summary>
    private const int Side = 64;

    /// <summary>The bits of an 8-bit sample.</summary>
    private const int SampleBits = 8;

    /// <summary>The components of an RGB pixel.</summary>
    private const int RgbComponents = 3;

    /// <summary>The size of the test images.</summary>
    private static readonly ImageSize Size = new(Side, Side);

    /// <summary>The text page drawn for the bilevel images: one pixel per glyph pixel, seed 3, no stray pixels.</summary>
    private static readonly Optimizing.BilevelTextStyle Text = new(1, 3, 0);

    /// <summary>Verifies that a cancelled token stops a JPEG image and a live one decodes it.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Jpeg_HonoursCancellation(CancellationToken cancellationToken)
    {
        var data = CodecTestImages.Jpeg(CodecTestImages.Gradient(Size, RgbComponents), Size, RgbComponents, cancellationToken);
        await CheckCancellation(CodecTestImages.Image(KnownName.DCTDecode, Size, SampleBits, KnownName.DeviceRGB, data));
    }

    /// <summary>Verifies that a cancelled token stops a JPEG 2000 image and a live one decodes it.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Jpeg2000_HonoursCancellation(CancellationToken cancellationToken)
    {
        var data = CodecTestImages.Jpeg2000(CodecTestImages.Gradient(Size, RgbComponents), Size, RgbComponents, false, cancellationToken);
        await CheckCancellation(CodecTestImages.Image(KnownName.JPXDecode, Size, 0, null, data));
    }

    /// <summary>Verifies that a cancelled token stops a JBIG2 image and a live one decodes it.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Jbig2_HonoursCancellation(CancellationToken cancellationToken)
    {
        var rows = Optimizing.BilevelTestPages.Text(Size, Text);
        var data = CodecTestImages.Jbig2(rows, Size, cancellationToken);
        await CheckCancellation(CodecTestImages.Image(KnownName.JBIG2Decode, Size, 1, KnownName.DeviceGray, data));
    }

    /// <summary>Verifies that a cancelled token stops a CCITT fax image and a live one decodes it.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Fax_HonoursCancellation(CancellationToken cancellationToken)
    {
        var rows = Optimizing.BilevelTestPages.Text(Size, Text);
        var stream = CodecTestImages.Image(KnownName.CCITTFaxDecode, Size, 1, KnownName.DeviceGray, CodecTestImages.Fax(rows, Size, cancellationToken));
        var parameters = new PdfDictionary(null);
        parameters.Add(KnownName.K, PdfValue.FromInteger(-1));
        parameters.Add(KnownName.Columns, PdfValue.FromInteger(Side));
        parameters.Add(KnownName.Rows, PdfValue.FromInteger(Side));
        stream.Dictionary.Add(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
        await CheckCancellation(stream);
    }

    /// <summary>Decodes a stream with a cancelled and then a live token.</summary>
    /// <param name="stream">The image stream.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task CheckCancellation(PdfStream stream)
    {
        await Assert.That(() => PdfImageDecoder.Decode(stream, null, new(true))).Throws<OperationCanceledException>();
        var image = PdfImageDecoder.Decode(stream, null, CancellationToken.None);
        await Assert.That(image).IsNotNull();
        await Assert.That(image!.Width).IsEqualTo(Side);
        await Assert.That(image.Height).IsEqualTo(Side);
    }
}
