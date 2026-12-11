// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests;

/// <summary>
/// Encodes test pixels with the HyperCodecs encoders and wraps them in PDF image streams, so tests can check how the PDF
/// side reads each filter's dictionary entries and hands the data to the codec.
/// </summary>
internal static class CodecTestImages
{
    /// <summary>The bits of an 8-bit sample.</summary>
    private const int EightBits = 8;

    /// <summary>The components of an RGB pixel.</summary>
    private const int RgbComponents = 3;

    /// <summary>The JPEG quality used for fixtures: high, so decoded samples stay close to the source.</summary>
    private const int JpegQuality = 95;

    /// <summary>Encodes grey or RGB samples as a baseline JPEG.</summary>
    /// <param name="samples">The samples, interleaved by pixel.</param>
    /// <param name="size">The image size.</param>
    /// <param name="components">1 for grey or 3 for RGB.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The JPEG bytes.</returns>
    internal static byte[] Jpeg(ReadOnlySpan<byte> samples, ImageSize size, int components, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var options = new JpegEncodingOptions(JpegQuality, 0);
        if (components == 1)
        {
            JpegEncoder.EncodeGray(samples, size, options, output, cancellationToken);
        }
        else
        {
            JpegEncoder.EncodeRedGreenBlue24(samples, size, options, JpegChromaSubsampling.Yuv444, output, cancellationToken);
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>Encodes 8-bit grey or RGB samples as a JP2 file.</summary>
    /// <param name="samples">The samples, interleaved by pixel.</param>
    /// <param name="size">The image size.</param>
    /// <param name="components">The channels of a pixel.</param>
    /// <param name="lossy">Whether the file may lose detail.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The JP2 bytes.</returns>
    internal static byte[] Jpeg2000(ReadOnlySpan<byte> samples, ImageSize size, int components, bool lossy, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Settings.EncodeJp2(samples, size, components, Jpeg2000Settings.For(size, lossy, JpegQuality), output, cancellationToken);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Encodes packed 1-bit rows (0 is black) as one lossless embedded JBIG2 stream.</summary>
    /// <param name="rows">The packed rows.</param>
    /// <param name="size">The image size.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The JBIG2 segments.</returns>
    internal static byte[] Jbig2(ReadOnlyMemory<byte> rows, ImageSize size, CancellationToken cancellationToken) =>
        BilevelJbig2.Choose(rows, size.Width, size.Height, PdfJbig2Mode.Lossless, long.MaxValue, cancellationToken)!.Data;

    /// <summary>Encodes packed 1-bit rows (0 is black) as CCITT Group 4 fax data with the PDF defaults.</summary>
    /// <param name="rows">The packed rows.</param>
    /// <param name="size">The image size.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The fax data.</returns>
    internal static byte[] Fax(ReadOnlySpan<byte> rows, ImageSize size, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var options = new CcittPdfFaxOptions(size, -1, false, false, true, false);
        CcittFax.EncodePdf(rows, options, output, cancellationToken);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Makes an image XObject stream with one filter or none.</summary>
    /// <param name="filter">The filter name, or <see langword="null"/> for unfiltered samples.</param>
    /// <param name="size">The image size.</param>
    /// <param name="bits">The bits per component, or zero to leave it out.</param>
    /// <param name="colorSpace">The colour space name, or <see langword="null"/> to leave it out.</param>
    /// <param name="data">The encoded data.</param>
    /// <returns>The stream.</returns>
    internal static PdfStream Image(KnownName? filter, ImageSize size, int bits, KnownName? colorSpace, byte[] data)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Add(KnownName.Type, PdfValue.FromName(KnownName.XObject));
        dictionary.Add(KnownName.Subtype, PdfValue.FromName(KnownName.Image));
        dictionary.Add(KnownName.Width, PdfValue.FromInteger(size.Width));
        dictionary.Add(KnownName.Height, PdfValue.FromInteger(size.Height));
        if (bits > 0)
        {
            dictionary.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(bits));
        }

        if (colorSpace is { } space)
        {
            dictionary.Add(KnownName.ColorSpace, PdfValue.FromName(space));
        }

        if (filter is { } name)
        {
            dictionary.Add(KnownName.Filter, PdfValue.FromName(name));
        }

        return new(dictionary, data);
    }

    /// <summary>Makes a gradient of 8-bit samples that differs in each channel.</summary>
    /// <param name="size">The image size.</param>
    /// <param name="components">The channels of a pixel.</param>
    /// <returns>The samples, interleaved by pixel.</returns>
    internal static byte[] Gradient(ImageSize size, int components)
    {
        var samples = new byte[size.Width * size.Height * components];
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                for (var c = 0; c < components; c++)
                {
                    samples[(((y * size.Width) + x) * components) + c] = (byte)(((x * (c + 1) * EightBits) + (y * RgbComponents)) & byte.MaxValue);
                }
            }
        }

        return samples;
    }
}
