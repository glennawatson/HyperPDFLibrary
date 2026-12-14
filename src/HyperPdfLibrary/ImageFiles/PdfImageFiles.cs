// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;
using HyperCodecs.Images.Gif;
using HyperCodecs.Images.Png;
using HyperCodecs.Images.Tiff;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.ImageFiles;

/// <summary>
/// Reads picture files into raster images a PDF can hold: PNG, GIF, BMP and TIFF, with the managed HyperCodecs readers. A
/// JPEG is not decoded here, because a PDF carries its bytes as they are (see <see cref="PdfDocumentCreator.AddImageFile(ReadOnlySpan{byte}, CancellationToken)"/>).
/// </summary>
public static class PdfImageFiles
{
    /// <summary>The most pixels a picture may have, so a small file cannot ask for gigabytes of pixels.</summary>
    private const long MaxPixels = 1L << 27;

    /// <summary>The most a picture may be wide or tall: the largest size a PDF image of this library is written with.</summary>
    private const int MaxSide = 65_535;

    /// <summary>Gets the signature of a PNG file.</summary>
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47];

    /// <summary>Gets the signature of a JPEG file.</summary>
    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];

    /// <summary>Gets the signature of a little-endian TIFF file.</summary>
    private static ReadOnlySpan<byte> TiffLittleSignature => [0x49, 0x49, 0x2A, 0x00];

    /// <summary>Gets the signature of a big-endian TIFF file.</summary>
    private static ReadOnlySpan<byte> TiffBigSignature => [0x4D, 0x4D, 0x00, 0x2A];

    /// <summary>Works out which picture format some bytes are, from their first few bytes.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <returns>The format, or <see cref="PdfImageFileFormat.Unknown"/>.</returns>
    public static PdfImageFileFormat Detect(ReadOnlySpan<byte> file)
    {
        if (file.StartsWith(PngSignature))
        {
            return PdfImageFileFormat.Png;
        }

        if (file.StartsWith(JpegSignature))
        {
            return PdfImageFileFormat.Jpeg;
        }

        if (file.StartsWith("GIF87a"u8) || file.StartsWith("GIF89a"u8))
        {
            return PdfImageFileFormat.Gif;
        }

        if (file.StartsWith("BM"u8))
        {
            return PdfImageFileFormat.Bmp;
        }

        return file.StartsWith(TiffLittleSignature) || file.StartsWith(TiffBigSignature) ? PdfImageFileFormat.Tiff : PdfImageFileFormat.Unknown;
    }

    /// <summary>Decodes a picture file.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <param name="cancellationToken">Cancels the decode between rows.</param>
    /// <returns>The picture: grey, RGB, BGRA with straight alpha, or one-bit.</returns>
    /// <exception cref="NotSupportedException">The format is not one this method reads, such as JPEG or an unknown format.</exception>
    /// <exception cref="InvalidDataException">The file is damaged, or uses a feature or size this library does not read.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfRasterImage Decode(ReadOnlySpan<byte> file, CancellationToken cancellationToken) => Detect(file) switch
    {
        PdfImageFileFormat.Png => DecodePng(file, cancellationToken),
        PdfImageFileFormat.Gif => DecodeGif(file, cancellationToken),
        PdfImageFileFormat.Bmp => DecodeBmp(file, cancellationToken),
        PdfImageFileFormat.Tiff => DecodeTiff(file, cancellationToken),
        _ => throw new NotSupportedException("The file is not a PNG, GIF, BMP or TIFF picture."),
    };

    /// <summary>Reads a stream to its end and decodes it as a picture file.</summary>
    /// <param name="stream">The stream, read from its current position.</param>
    /// <param name="cancellationToken">Cancels the read and the decode.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The format is not one this method reads.</exception>
    /// <exception cref="InvalidDataException">The file is damaged, or uses a feature or size this library does not read.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static async ValueTask<PdfRasterImage> DecodeAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        await using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return Decode(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), cancellationToken);
    }

    /// <summary>Checks the size a file declares before its pixels are allocated.</summary>
    /// <param name="size">The picture's size.</param>
    /// <exception cref="InvalidDataException">The size is not positive, or is more than the limits allow.</exception>
    internal static void CheckSize(ImageSize size)
    {
        if (size.Width <= 0 || size.Height <= 0 || size.Width > MaxSide || size.Height > MaxSide || (long)size.Width * size.Height > MaxPixels)
        {
            throw new InvalidDataException("The picture's size is zero or larger than this library reads.");
        }
    }

    /// <summary>Reads a PNG in the smallest layout that keeps its colours and transparency.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The picture.</returns>
    private static PdfRasterImage DecodePng(ReadOnlySpan<byte> file, CancellationToken cancellationToken)
    {
        var png = PngDecoder.OpenPackedSpan(file, cancellationToken);
        CheckSize(png.Size);
        var pixels = new byte[png.RasterByteCount];
        png.DecodeRaster(pixels, cancellationToken);
        var format = png.RasterFormat switch
        {
            PngRasterFormat.Bilevel1 => PdfRasterFormat.Bilevel1,
            PngRasterFormat.Gray8 => PdfRasterFormat.Gray8,
            PngRasterFormat.RedGreenBlue24 => PdfRasterFormat.Rgb24,
            _ => PdfRasterFormat.Bgra32,
        };
        return new(format, png.Size.Width, png.Size.Height, pixels);
    }

    /// <summary>Reads the first image of a GIF, placed on the file's screen, as RGB or, when it has a transparent colour, BGRA.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The picture.</returns>
    private static PdfRasterImage DecodeGif(ReadOnlySpan<byte> file, CancellationToken cancellationToken)
    {
        var gif = GifImages.OpenFirstImage(file, GifFirstImageReadMode.PdfCompatible, cancellationToken);
        CheckSize(gif.Size);
        if (gif.IsOpaque)
        {
            var rgb = new byte[gif.RedGreenBlue24ByteCount];
            gif.DecodeRedGreenBlue24(rgb, cancellationToken);
            return new(PdfRasterFormat.Rgb24, gif.Size.Width, gif.Size.Height, rgb);
        }

        var bgra = new byte[gif.Size.RedGreenBlueAlphaByteCount];
        gif.DecodeBlueGreenRedAlpha32(bgra, cancellationToken);
        return new(PdfRasterFormat.Bgra32, gif.Size.Width, gif.Size.Height, bgra);
    }

    /// <summary>Reads a Windows bitmap as one-bit, RGB or BGRA rows.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The picture.</returns>
    private static PdfRasterImage DecodeBmp(ReadOnlySpan<byte> file, CancellationToken cancellationToken)
    {
        // Bitmaps from other tools often declare the wrong file size or a short palette; read them as image viewers do.
        var bmp = BmpImages.OpenRaster(file, BmpRasterReadMode.Compatible, cancellationToken);
        CheckSize(bmp.Size);
        var pixels = new byte[bmp.ByteCount];
        bmp.Decode(pixels, cancellationToken);
        var format = bmp.Format switch
        {
            BmpRasterFormat.Bilevel1 => PdfRasterFormat.Bilevel1,
            BmpRasterFormat.RedGreenBlue24 => PdfRasterFormat.Rgb24,
            _ => PdfRasterFormat.Bgra32,
        };
        return new(format, bmp.Size.Width, bmp.Size.Height, pixels);
    }

    /// <summary>Reads the first page of a TIFF in the smallest layout that keeps its colours and alpha.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The picture.</returns>
    private static PdfRasterImage DecodeTiff(ReadOnlySpan<byte> file, CancellationToken cancellationToken)
    {
        var tiff = TiffImages.OpenRasterSpan(file, 0, TiffRasterConversion.Nearest, cancellationToken);
        CheckSize(tiff.Size);
        var pixels = new byte[tiff.ByteCount];
        tiff.Decode(pixels, cancellationToken);
        var format = tiff.Format switch
        {
            TiffRasterFormat.Bilevel1 => PdfRasterFormat.Bilevel1,
            TiffRasterFormat.Gray8 => PdfRasterFormat.Gray8,
            TiffRasterFormat.RedGreenBlue24 => PdfRasterFormat.Rgb24,
            _ => PdfRasterFormat.Bgra32,
        };
        return new(format, tiff.Size.Width, tiff.Size.Height, pixels);
    }
}
