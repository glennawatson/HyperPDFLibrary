// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Png;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Export;

/// <summary>
/// Writes a raster image, such as a rendered page, as a picture file. All of the encoders are managed code and need no
/// image library from the host. Formats with no alpha channel place transparent pixels over white.
/// </summary>
public static class PdfRasterFiles
{
    /// <summary>The number of bytes in a BGRA pixel.</summary>
    private const int BgraBytes = 4;

    /// <summary>The offset of the alpha byte in a BGRA pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The JPEG quality a page or image is written with.</summary>
    private const int DefaultJpegQuality = 75;

    /// <summary>Gets the file name extension, with no dot, that goes with a format.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The extension.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The format is not known.</exception>
    public static string GetExtension(PdfRasterFileFormat format) => format switch
    {
        PdfRasterFileFormat.Png => "png",
        PdfRasterFileFormat.Jpeg => "jpg",
        PdfRasterFileFormat.Tiff => "tif",
        PdfRasterFileFormat.Bmp => "bmp",
        PdfRasterFileFormat.Pnm => "pnm",
        PdfRasterFileFormat.Pam => "pam",
        PdfRasterFileFormat.Tga => "tga",
        PdfRasterFileFormat.Psd => "psd",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "The file format is not known."),
    };

    /// <summary>Makes a straight-alpha image from the premultiplied BGRA pixels the page renderer writes.</summary>
    /// <param name="premultiplied">The pixels, rows packed with no padding.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>The image, to pass to <see cref="Encode(PdfRasterImage, PdfRasterFileFormat, CancellationToken)"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive.</exception>
    /// <exception cref="ArgumentException">The pixels do not fill the image.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PdfRasterImage FromPremultipliedBgra(ReadOnlySpan<byte> premultiplied, int width, int height) =>
        RasterSamples.ToStraight(premultiplied, width, height);

    /// <summary>Encodes a page renderer's premultiplied BGRA pixels directly as PNG.</summary>
    /// <param name="pixels">The borrowed pixels, top row first.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="stride">The bytes between row starts, including any padding.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The PNG bytes, with straight alpha when the image has transparency.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions are not positive or the stride is too short.</exception>
    /// <exception cref="ArgumentException">The pixels do not fill the specified rows.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static byte[] EncodePremultipliedBgra(ReadOnlySpan<byte> pixels, int width, int height, int stride, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var rowBytes = (long)width * BgraBytes;
        ArgumentOutOfRangeException.ThrowIfLessThan((long)stride, rowBytes, nameof(stride));
        if (pixels.Length < ((long)stride * (height - 1)) + rowBytes)
        {
            throw new ArgumentException("The pixels do not fill the specified rows.", nameof(pixels));
        }

        cancellationToken.ThrowIfCancellationRequested();

        // An opaque image is written as RGB, which is smaller than RGBA and needs no division by alpha.
        var layout = IsOpaque(pixels, width, height, stride) ? PngInputLayout.BlueGreenRedUnused8 : PngInputLayout.PremultipliedBlueGreenRedAlpha8;
        var output = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(pixels, new(width, height), stride, layout, false, output, cancellationToken);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Encodes an image as a picture file.</summary>
    /// <param name="image">The image: grey, RGB, BGRA with straight alpha, or one-bit.</param>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the encode.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive, the format is not known, or the image is too large for the format.</exception>
    /// <exception cref="ArgumentException">The pixels do not fill the image.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static byte[] Encode(PdfRasterImage image, PdfRasterFileFormat format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        image.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        var samples = RasterSamples.From(image);
        return format switch
        {
            PdfRasterFileFormat.Png => EncodePng(samples, cancellationToken),
            PdfRasterFileFormat.Jpeg => EncodeJpeg(samples.OverWhite(), cancellationToken),
            PdfRasterFileFormat.Tiff => EncodeFile(ImageFileFormat.Tiff, samples, cancellationToken),
            PdfRasterFileFormat.Bmp => EncodeFile(ImageFileFormat.Bmp, samples, cancellationToken),

            // PGM and PPM have no alpha, and HyperCodecs drops it, so transparency is placed over white first.
            PdfRasterFileFormat.Pnm => EncodeFile(samples.IsGrey ? ImageFileFormat.Pgm : ImageFileFormat.Ppm, samples.OverWhite(), cancellationToken),
            PdfRasterFileFormat.Pam => EncodeFile(ImageFileFormat.Pam, samples, cancellationToken),
            PdfRasterFileFormat.Tga => EncodeFile(ImageFileFormat.Tga, samples, cancellationToken),
            PdfRasterFileFormat.Psd => EncodeFile(ImageFileFormat.Psd, samples, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "The file format is not known."),
        };
    }

    /// <summary>Encodes an image as a picture file and writes it to a stream.</summary>
    /// <param name="image">The image.</param>
    /// <param name="format">The file format.</param>
    /// <param name="destination">The stream to write the file to.</param>
    /// <param name="cancellationToken">Cancels the encode and the write.</param>
    /// <returns>A task that completes when the file is written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive, the format is not known, or the image is too large for the format.</exception>
    /// <exception cref="ArgumentException">The pixels do not fill the image.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static async ValueTask EncodeAsync(PdfRasterImage image, PdfRasterFileFormat format, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);

        // The encode runs inline, then the bytes are written with real asynchronous I/O.
        var file = Encode(image, format, cancellationToken);
        await destination.WriteAsync(file, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Encodes samples through the HyperCodecs writer for a file format.</summary>
    /// <param name="format">The file format.</param>
    /// <param name="samples">The samples.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The file's bytes.</returns>
    private static byte[] EncodeFile(ImageFileFormat format, RasterSamples samples, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(format, samples.ToRedGreenBlueAlpha(), new(samples.Width, samples.Height), output, cancellationToken);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Encodes straight-alpha samples as a PNG file.</summary>
    /// <param name="samples">The samples: grey, red-green-blue, or red-green-blue-alpha.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The file's bytes.</returns>
    private static byte[] EncodePng(RasterSamples samples, CancellationToken cancellationToken)
    {
        var layout = samples.Channels switch
        {
            RasterSamples.GreyChannels => PngInputLayout.Gray8,
            RasterSamples.RgbChannels => PngInputLayout.RedGreenBlue24,
            _ => PngInputLayout.RedGreenBlueAlpha8,
        };
        var output = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(samples.Data, new(samples.Width, samples.Height), samples.RowBytes, layout, false, output, cancellationToken);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Encodes grey or red-green-blue samples as a JPEG at quality 75 with a quarter of the colour detail.</summary>
    /// <param name="samples">The samples, with any transparency already placed over white.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The file's bytes.</returns>
    private static byte[] EncodeJpeg(RasterSamples samples, CancellationToken cancellationToken)
    {
        var size = new ImageSize(samples.Width, samples.Height);
        var options = new JpegEncodingOptions(DefaultJpegQuality, 0) { OptimizeHuffman = true };
        var output = new ArrayBufferWriter<byte>();
        if (samples.IsGrey)
        {
            JpegEncoder.EncodeGray(samples.Data, size, options, output, cancellationToken);
        }
        else
        {
            JpegEncoder.EncodeRedGreenBlue24(samples.Data, size, options, JpegChromaSubsampling.Yuv420, output, cancellationToken);
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>Determines whether every pixel of premultiplied BGRA rows is fully opaque.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="stride">The bytes between row starts.</param>
    /// <returns><see langword="true"/> when no pixel has any transparency.</returns>
    private static bool IsOpaque(ReadOnlySpan<byte> pixels, int width, int height, int stride)
    {
        for (var y = 0; y < height; y++)
        {
            var row = pixels.Slice(y * stride, width * BgraBytes);
            for (var alpha = AlphaOffset; alpha < row.Length; alpha += BgraBytes)
            {
                if (row[alpha] != byte.MaxValue)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
