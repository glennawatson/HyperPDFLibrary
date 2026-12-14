// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Jpeg;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Graphics.Images;

/// <summary>
/// Interprets JPEG component samples through the PDF color space and decode array. Ordinary gray and YCbCr images
/// use the configured image codec when available. CMYK, untransformed RGB and JPEGs the image codec cannot read use the
/// HyperCodecs DCTDecode reader.
/// </summary>
internal static class JpegImageDecoder
{
    /// <summary>What the repair log says about a JPEG that ends before its end-of-image marker.</summary>
    private const string TruncatedMessage = "A JPEG image ends without its end marker; the part that decoded is used.";

    /// <summary>The components of a two-channel JPEG, which only a two-component colour space can interpret.</summary>
    private const int TwoComponents = 2;

    /// <summary>The components of an RGB JPEG.</summary>
    private const int RgbComponents = 3;

    /// <summary>The bits of a JPEG sample.</summary>
    private const int SampleBits = 8;

    /// <summary>The offset of the red byte in a BGRA pixel.</summary>
    private const int RedIndex = 2;

    /// <summary>The samples in an 8x8 block.</summary>
    private const int BlockSamples = 64;

    /// <summary>
    /// The most 8x8 blocks, counting every component, that one input byte may be said to describe. Each block needs at
    /// least one bit, so this tolerates a truncated file and still stops a tiny file from claiming a huge image.
    /// </summary>
    private const long BlocksPerInputByte = 128;

    /// <summary>The blocks a file may claim beyond what its length allows, so small images are never refused.</summary>
    private const long BlockAllowance = 1024;

    /// <summary>Decodes a JPEG image, reporting data that ends before its end-of-image marker.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="data">The JPEG data.</param>
    /// <param name="colorTransform">The <c>/ColorTransform</c> decode parameter, or <see cref="JpegInfo.NoColorTransform"/>.</param>
    /// <param name="context">The open context that receives the report, or <see langword="null"/>.</param>
    /// <param name="objectNumber">The image stream's object number, or 0.</param>
    /// <param name="imageCodec">The optional provider codec.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    /// <returns>The image, <see langword="null"/> when it is too large, or an image marked unsupported when no decoder can read it.</returns>
    internal static PdfImageData? Decode(
        in ImageHeader header,
        ReadOnlySpan<byte> data,
        int colorTransform,
        PdfOpenContext? context,
        int objectNumber,
        IPdfImageCodec? imageCodec,
        CancellationToken cancellationToken)
    {
        var scratchPools = context?.ScratchPools ?? new();
        cancellationToken.ThrowIfCancellationRequested();
        ReportIfTruncated(data, context, objectNumber);
        if (!TryReadFrame(data, out var information, cancellationToken))
        {
            return Unsupported(header);
        }

        if ((long)information.Size.Width * information.Size.Height > ImageHeader.MaxPixels)
        {
            return null;
        }

        // A header that claims far more image than the data could hold is damaged or hostile; refuse it before renting buffers.
        if (!IsPlausibleSize(information, data.Length))
        {
            return Unsupported(header);
        }

        var image = UsesProvider(data, information, colorTransform) ? DecodeProvider(header, data, information, imageCodec, scratchPools) : null;
        image ??= DecodeManaged(header, data, information, colorTransform, scratchPools, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return image ?? Unsupported(header);
    }

    /// <summary>Checks that an image of the declared size can be described by data of the given length.</summary>
    /// <param name="information">The JPEG's size and components.</param>
    /// <param name="dataLength">The length of the JPEG data.</param>
    /// <returns><see langword="false"/> when the header claims far more blocks than the data could hold.</returns>
    internal static bool IsPlausibleSize(in JpegPdfInformation information, int dataLength) =>
        (long)information.Size.Width * information.Size.Height * information.Components / BlockSamples
        <= (dataLength * BlocksPerInputByte) + BlockAllowance;

    /// <summary>Reads a JPEG's size and component count, accepting the legacy frames PDF files hold.</summary>
    /// <param name="data">The JPEG data.</param>
    /// <param name="information">Receives the size and components.</param>
    /// <returns><see langword="false"/> when the JPEG is damaged or uses a coding the reader does not support.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryReadInformation(ReadOnlySpan<byte> data, out JpegPdfInformation information) =>
        TryReadFrame(data, out information, CancellationToken.None);

    /// <summary>Reads JPEG dimensions and channel information with cancellation.</summary>
    /// <param name="data">The encoded image.</param>
    /// <param name="information">Receives the frame information.</param>
    /// <param name="cancellationToken">Cancels reading the header.</param>
    /// <returns>Whether the information could be read.</returns>
    internal static bool TryReadFrame(ReadOnlySpan<byte> data, out JpegPdfInformation information, CancellationToken cancellationToken)
    {
        try
        {
            information = JpegPdfImages.GetInformation(data, JpegPdfReadMode.Compatible, cancellationToken);
            return true;
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            information = default;
            return false;
        }
    }

    /// <summary>Checks whether the JPEG reader rejected the input rather than being interrupted.</summary>
    /// <param name="error">The error from the codec.</param>
    /// <returns>Whether to report an unsupported image.</returns>
    internal static bool IsUnreadable(Exception error) => error is InvalidDataException or NotSupportedException;

    /// <summary>Maps a <c>/ColorTransform</c> value to the reader's transform choice.</summary>
    /// <param name="colorTransform">The value, or <see cref="JpegInfo.NoColorTransform"/>.</param>
    /// <returns>The transform.</returns>
    internal static JpegPdfColorTransform TransformOf(int colorTransform) => colorTransform switch
    {
        JpegInfo.NoColorTransform => JpegPdfColorTransform.Automatic,
        0 => JpegPdfColorTransform.None,
        _ => JpegPdfColorTransform.Convert,
    };

    /// <summary>
    /// Determines whether the provider codec may read the file: 8-bit gray, or YCbCr that converts to RGB. CMYK, untransformed
    /// RGB, two channels and more than 8 bits need the raw samples only the managed reader gives.
    /// </summary>
    /// <param name="data">The JPEG data.</param>
    /// <param name="information">The JPEG's size and components.</param>
    /// <param name="colorTransform">The <c>/ColorTransform</c> value.</param>
    /// <returns><see langword="true"/> when the provider codec may be tried first.</returns>
    private static bool UsesProvider(ReadOnlySpan<byte> data, in JpegPdfInformation information, int colorTransform) =>
        information.Components is 1 or RgbComponents
        && JpegMarkers.TryReadInfo(data, out var info)
        && info.Precision == SampleBits
        && (info.Components == 1 || info.UsesColorTransform(colorTransform));

    /// <summary>Reports JPEG data that ends before its end-of-image marker.</summary>
    /// <param name="data">The JPEG data.</param>
    /// <param name="context">The open context, or <see langword="null"/>.</param>
    /// <param name="objectNumber">The image stream's object number, or 0.</param>
    private static void ReportIfTruncated(ReadOnlySpan<byte> data, PdfOpenContext? context, int objectNumber)
    {
        // A cut-off scan leaves no end marker, so one tail check covers both decoders. The context keeps each report once per stream.
        if (context is not null && !JpegMarkers.EndsWithEndOfImage(data))
        {
            PdfOpenContext.Report(context, PdfDiagnosticCode.TruncatedStream, TruncatedMessage, objectNumber, -1);
        }
    }

    /// <summary>Creates the result for a JPEG that no decoder can read.</summary>
    /// <param name="header">The image header.</param>
    /// <returns>An image with no pixels that names the JPEG codec.</returns>
    private static PdfImageData Unsupported(in ImageHeader header) =>
        new(header.Width, header.Height, [], header.IsStencil, header.Interpolate, PdfImageCodec.Jpeg);

    /// <summary>Gets the header an 8-bit JPEG decodes with: the JPEG's size, and a colour space that has its component count.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="information">The JPEG's size and components.</param>
    /// <returns>The header for sample decoding.</returns>
    private static ImageHeader ForSamples(in ImageHeader header, in JpegPdfInformation information)
    {
        var space = header.ColorSpace;
        var matches = space is not null && space.Components == information.Components;
        var (width, height) = information.Size;
        return header with
        {
            Width = width,
            Height = height,
            BitsPerComponent = SampleBits,
            IsStencil = false,
            ColorSpace = matches ? space : PdfColorSpace.FromComponents(information.Components),
            Decode = matches ? header.Decode : null,

            // The halvings were counted from the size the image dictionary gives, and a mask plane has that size. A JPEG
            // of another size is left at full size for the caller, which works out the halvings that still apply from the
            // size it gets back and applies the mask to the decoded image.
            BoxLevels = width == header.Width && height == header.Height ? header.BoxLevels : 0,
        };
    }

    /// <summary>Decodes with the HyperCodecs reader and runs the component planes through the colour space.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="data">The JPEG data.</param>
    /// <param name="information">The JPEG's size and components.</param>
    /// <param name="colorTransform">The <c>/ColorTransform</c> value.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    /// <returns>The image, or <see langword="null"/> when the JPEG cannot be decoded.</returns>
    private static PdfImageData? DecodeManaged(
        in ImageHeader header,
        ReadOnlySpan<byte> data,
        in JpegPdfInformation information,
        int colorTransform,
        ScratchPools scratchPools,
        CancellationToken cancellationToken)
    {
        // No device colour space has two components, so such a JPEG needs an image colour space that does.
        if (information.Components == TwoComponents && header.ColorSpace?.Components != TwoComponents)
        {
            return null;
        }

        var length = information.ByteCount;
        var pool = scratchPools.Get<byte>();
        var planes = pool.Rent(length);
        try
        {
            var samples = planes.AsSpan(0, length);
            try
            {
                _ = JpegPdfImages.Decode(data, samples, TransformOf(colorTransform), JpegPdfReadMode.Compatible, cancellationToken);
            }
            catch (Exception e) when (IsUnreadable(e))
            {
                return null;
            }

            var (width, height) = information.Size;
            return PdfImageDecoder.DecodeRows(ForSamples(header, information), new PlanarImageRows(samples, width, height, information.Components), scratchPools);
        }
        finally
        {
            pool.Return(planes);
        }
    }

    /// <summary>Decodes ordinary gray or RGB JPEG pixels using the configured image codec.</summary>
    /// <param name="header">The PDF image header.</param>
    /// <param name="data">The JPEG bytes.</param>
    /// <param name="information">The JPEG dimensions and component layout.</param>
    /// <param name="codec">The optional provider codec.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    /// <returns>The decoded image, or null when the provider cannot decode it.</returns>
    private static PdfImageData? DecodeProvider(in ImageHeader header, ReadOnlySpan<byte> data, in JpegPdfInformation information, IPdfImageCodec? codec, ScratchPools scratchPools)
    {
        if (codec is null)
        {
            return null;
        }

        if (information.Components == 1)
        {
            return DecodeGray(codec, data, ForSamples(header, information), scratchPools);
        }

        // A BGRA result has already discarded the source samples needed for colour keys and masked box reduction.
        if (header.ColorKey is not null || header.BoxLevels > 0)
        {
            return null;
        }

        var (width, height) = information.Size;
        var pixels = PixelMemory.Allocate((long)width * height * PixelConverter.BytesPerPixel, out var pinned);
        if (!codec.TryDecodeJpeg(data, new(width, height, PdfImagePixelFormat.Bgra8888), pixels))
        {
            return null;
        }

        Recolor(header with { Width = width, Height = height }, pixels, scratchPools);
        return new(width, height, pixels, false, header.Interpolate, PdfImageCodec.None) { IsPinned = pinned };
    }

    /// <summary>Runs decoded gray samples through the PDF color space and decode array.</summary>
    /// <param name="codec">The configured image decoder.</param>
    /// <param name="data">The JPEG bytes.</param>
    /// <param name="header">The image header with JPEG dimensions.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    /// <returns>The interpreted image, or null when decoding fails.</returns>
    private static PdfImageData? DecodeGray(IPdfImageCodec codec, ReadOnlySpan<byte> data, in ImageHeader header, ScratchPools scratchPools)
    {
        var length = header.Width * header.Height;
        var pool = scratchPools.Get<byte>();
        var gray = pool.Rent(length);
        try
        {
            var samples = gray.AsSpan(0, length);
            return codec.TryDecodeJpeg(data, new(header.Width, header.Height, PdfImagePixelFormat.Gray8), samples)
                ? PdfImageDecoder.DecodeSamples(header, samples, scratchPools)
                : null;
        }
        finally
        {
            pool.Return(gray);
        }
    }

    /// <summary>Applies a /Decode array or a non-RGB three-component colour space to decoded RGB pixels.</summary>
    /// <param name="header">The image header.</param>
    /// <param name="pixels">The BGRA pixels, converted in place.</param>
    /// <param name="scratchPools">The bounded cache.</param>
    private static void Recolor(in ImageHeader header, byte[] pixels, ScratchPools scratchPools)
    {
        var space = header.ColorSpace;
        if (space is null || space.Components != RgbComponents || (header.Decode is null && space.Kind == PdfColorSpaceKind.DeviceRgb))
        {
            return;
        }

        var unpacker = new SampleUnpacker(SampleBits, RgbComponents, header.GetDecode(), space, null);
        var pool = scratchPools.Get<byte>();
        var samples = pool.Rent(header.Width * RgbComponents);
        try
        {
            for (var y = 0; y < header.Height; y++)
            {
                var row = pixels.AsSpan(y * header.Width * PixelConverter.BytesPerPixel, header.Width * PixelConverter.BytesPerPixel);
                for (var x = 0; x < header.Width; x++)
                {
                    var pixel = row.Slice(x * PixelConverter.BytesPerPixel, PixelConverter.BytesPerPixel);
                    var sample = samples.AsSpan(x * RgbComponents, RgbComponents);
                    sample[0] = unpacker.Map(0, pixel[RedIndex]);
                    sample[1] = unpacker.Map(1, pixel[1]);
                    sample[RedIndex] = unpacker.Map(RedIndex, pixel[0]);
                }

                space.ConvertRow(samples, row, header.Width);
            }
        }
        finally
        {
            pool.Return(samples);
        }
    }
}
