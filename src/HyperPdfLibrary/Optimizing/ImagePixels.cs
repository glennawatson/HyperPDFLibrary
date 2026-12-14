// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Optimizing;

/// <summary>Unpacks grey or RGBX samples, shrinks them with HyperCodecs or the host, and decodes and encodes JPEG.</summary>
internal static class ImagePixels
{
    /// <summary>The bytes of an RGBX pixel.</summary>
    internal const int RgbxBytes = 4;

    /// <summary>The bytes of an RGB sample triple.</summary>
    private const int RgbBytes = 3;

    /// <summary>The index of blue in a pixel.</summary>
    private const int Blue = 2;

    /// <summary>The value of an opaque channel.</summary>
    private const byte Opaque = 0xFF;

    /// <summary>The bytes of a 128-bit vector.</summary>
    private const int VectorBytes = 16;

    /// <summary>The pixels converted by one vector step.</summary>
    private const int VectorPixels = 4;

    /// <summary>The smallest shrink factor at which to average whole blocks before resampling.</summary>
    private const int MinBoxFactor = 2;

    /// <summary>Gets the bytes per pixel of a pixel layout.</summary>
    /// <param name="components">One for grey, three for RGB.</param>
    /// <returns>1 or 4.</returns>
    internal static int PixelBytes(int components) => components == 1 ? 1 : RgbxBytes;

    /// <summary>Copies 8-bit samples into pixels: grey as is, RGB widened to RGBX.</summary>
    /// <param name="samples">The samples, rows packed.</param>
    /// <param name="components">One for grey, three for RGB.</param>
    /// <param name="pixelCount">The pixels.</param>
    /// <param name="pixels">Receives the pixels.</param>
    internal static void FromSamples(ReadOnlySpan<byte> samples, int components, int pixelCount, ref PooledBuffer pixels)
    {
        if (components == 1)
        {
            pixels.Write(samples[..pixelCount]);
            return;
        }

        var target = pixels.GetSpan(pixelCount * RgbxBytes);
        var done = WidenVectors(samples, target, pixelCount, Vector128.IsHardwareAccelerated);
        for (var i = done; i < pixelCount; i++)
        {
            var source = samples.Slice(i * RgbBytes, RgbBytes);
            var pixel = target.Slice(i * RgbxBytes, RgbxBytes);
            pixel[0] = source[0];
            pixel[1] = source[1];
            pixel[Blue] = source[Blue];
            pixel[RgbBytes] = Opaque;
        }

        pixels.Advance(pixelCount * RgbxBytes);
    }

    /// <summary>Packs pixels into 8-bit samples: grey as is, RGBX narrowed to RGB.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="components">One for grey, three for RGB.</param>
    /// <param name="pixelCount">The number of pixels to pack.</param>
    /// <param name="samples">Receives the samples.</param>
    internal static void ToSamples(ReadOnlySpan<byte> pixels, int components, int pixelCount, ref PooledBuffer samples)
    {
        if (components == 1)
        {
            samples.Write(pixels[..pixelCount]);
            return;
        }

        var target = samples.GetSpan(pixelCount * RgbBytes);
        var done = NarrowVectors(pixels, target, pixelCount, Vector128.IsHardwareAccelerated);
        for (var i = done; i < pixelCount; i++)
        {
            var source = pixels.Slice(i * RgbxBytes, RgbBytes);
            source.CopyTo(target.Slice(i * RgbBytes, RgbBytes));
        }

        samples.Advance(pixelCount * RgbBytes);
    }

    /// <summary>
    /// Widens four RGB pixels at a time to RGBX with a byte shuffle. Each step reads sixteen bytes, so the last few pixels are
    /// left to the caller.
    /// </summary>
    /// <param name="samples">The RGB samples.</param>
    /// <param name="target">Receives the RGBX pixels.</param>
    /// <param name="pixelCount">The pixels to convert.</param>
    /// <param name="accelerated">Whether the host accelerates 128-bit vector operations.</param>
    /// <returns>The pixels converted; the caller converts the rest.</returns>
    internal static int WidenVectors(ReadOnlySpan<byte> samples, Span<byte> target, int pixelCount, bool accelerated)
    {
        if (!accelerated)
        {
            return 0;
        }

        // Source bytes 0 1 2 _ 3 4 5 _ 6 7 8 _ 9 10 11 _: a lane of 0x80 selects nothing and comes out zero, and the alpha mask then sets it to opaque.
        var widen = Vector128.Create(0x8005040380020100UL, 0x800B0A0980080706UL).AsByte();
        var alpha = Vector128.Create(0xFF000000FF000000UL).AsByte();
        ref var source = ref MemoryMarshal.GetReference(samples);
        ref var destination = ref MemoryMarshal.GetReference(target);
        var i = 0;
        for (; (i * RgbBytes) + VectorBytes <= pixelCount * RgbBytes; i += VectorPixels)
        {
            var rgb = Vector128.LoadUnsafe(ref source, (nuint)(i * RgbBytes));
            (Vector128.Shuffle(rgb, widen) | alpha).StoreUnsafe(ref destination, (nuint)(i * RgbxBytes));
        }

        return i;
    }

    /// <summary>
    /// Narrows four RGBX pixels at a time to RGB with a byte shuffle. Each step stores sixteen bytes, of which twelve are new,
    /// and the next step overwrites the rest, so the last few pixels are left to the caller.
    /// </summary>
    /// <param name="pixels">The RGBX pixels.</param>
    /// <param name="target">Receives the RGB samples.</param>
    /// <param name="pixelCount">The pixels to convert.</param>
    /// <param name="accelerated">Whether the host accelerates 128-bit vector operations.</param>
    /// <returns>The pixels converted; the caller converts the rest.</returns>
    internal static int NarrowVectors(ReadOnlySpan<byte> pixels, Span<byte> target, int pixelCount, bool accelerated)
    {
        if (!accelerated)
        {
            return 0;
        }

        // Source bytes 0 1 2 4 5 6 8 9 10 12 13 14 then four unused lanes.
        var narrow = Vector128.Create(0x0908060504020100UL, 0x808080800E0D0C0AUL).AsByte();
        ref var source = ref MemoryMarshal.GetReference(pixels);
        ref var destination = ref MemoryMarshal.GetReference(target);
        var i = 0;
        for (; (i * RgbBytes) + VectorBytes <= pixelCount * RgbBytes; i += VectorPixels)
        {
            Vector128.Shuffle(Vector128.LoadUnsafe(ref source, (nuint)(i * RgbxBytes)), narrow).StoreUnsafe(ref destination, (nuint)(i * RgbBytes));
        }

        return i;
    }

    /// <summary>Shrinks pixels to a target size, averaging whole blocks before resampling to the exact size.</summary>
    /// <param name="codec">The optional host image codec.</param>
    /// <param name="source">The pixels.</param>
    /// <param name="size">The source size and layout.</param>
    /// <param name="targetWidth">The target width.</param>
    /// <param name="targetHeight">The target height.</param>
    /// <param name="output">Receives the target pixels.</param>
    /// <param name="cancellationToken">Cancels resampling.</param>
    /// <returns><see langword="true"/> when the resample ran.</returns>
    internal static bool Downsample(IPdfImageCodec? codec, ReadOnlySpan<byte> source, PixelSize size, int targetWidth, int targetHeight, ref PooledBuffer output, CancellationToken cancellationToken)
    {
        var bytes = PixelBytes(size.Components);
        var sourceSize = new ImageSize(size.Width, size.Height);
        var targetSize = new ImageSize(targetWidth, targetHeight);
        var layout = size.Components == 1 ? ImageResampleLayout.Gray8 : ImageResampleLayout.RedGreenBlueUnused8;
        var pixels = source[..(size.Width * size.Height * bytes)];
        if (codec is null)
        {
            var length = checked(targetWidth * targetHeight * bytes);
            var destination = output.GetSpan(length)[..length];
            if (targetWidth <= size.Width && targetHeight <= size.Height)
            {
                ImageEdits.Downsample(pixels, sourceSize, targetSize, layout, destination, cancellationToken);
            }
            else
            {
                ImageEdits.ResizeBilinear(pixels, sourceSize, targetSize, layout, destination, cancellationToken);
            }

            output.Advance(length);
            return true;
        }

        // A host resampler gets the whole-box average first, as the managed path takes it, then resizes to the exact size.
        var factor = Math.Min(size.Width / targetWidth, size.Height / targetHeight);
        if (factor < MinBoxFactor)
        {
            return HostResample(codec, pixels, size, targetWidth, targetHeight, ref output);
        }

        var reducedSize = ImageEdits.GetBoxReducedSize(sourceSize, factor, layout);
        var reduced = new PooledBuffer(reducedSize.Width * reducedSize.Height * bytes);
        try
        {
            var reducedLength = reducedSize.Width * reducedSize.Height * bytes;
            ImageEdits.ReduceBox(pixels, sourceSize, factor, layout, reduced.GetSpan(reducedLength)[..reducedLength], cancellationToken);
            reduced.Advance(reducedLength);
            return HostResample(codec, reduced.WrittenSpan, new(reducedSize.Width, reducedSize.Height, size.Components), targetWidth, targetHeight, ref output);
        }
        finally
        {
            reduced.Dispose();
        }
    }

    /// <summary>Encodes pixels as a JPEG with the HyperCodecs JPEG writer.</summary>
    /// <param name="pixels">The gray or RGBX pixels.</param>
    /// <param name="size">The source dimensions and layout.</param>
    /// <param name="options">The JPEG settings.</param>
    /// <param name="subsampling">How much colour detail a colour image keeps.</param>
    /// <param name="output">Receives the JPEG candidate.</param>
    /// <param name="cancellationToken">Cancels the encode.</param>
    internal static void EncodeJpeg(
        ReadOnlySpan<byte> pixels,
        PixelSize size,
        in JpegEncodingOptions options,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> output,
        CancellationToken cancellationToken)
    {
        var imageSize = new ImageSize(size.Width, size.Height);
        var count = size.Width * size.Height;
        if (size.Components == 1)
        {
            JpegEncoder.EncodeGray(pixels[..count], imageSize, options, output, cancellationToken);
            return;
        }

        JpegEncoder.Encode(pixels[..(count * RgbxBytes)], imageSize, options, subsampling, output, cancellationToken);
    }

    /// <summary>Decodes JPEG pixels with the HyperCodecs DCTDecode reader.</summary>
    /// <param name="jpeg">The JPEG bytes.</param>
    /// <param name="components">One for gray, three for RGBX.</param>
    /// <param name="pixels">Receives the decoded pixels.</param>
    /// <param name="size">Receives the JPEG dimensions.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>True when usable pixels were decoded.</returns>
    internal static bool TryDecodeJpeg(ReadOnlySpan<byte> jpeg, int components, ref PooledBuffer pixels, out PixelSize size, CancellationToken cancellationToken)
    {
        size = default;
        if (!JpegImageDecoder.TryReadInformation(jpeg, out var information) || information.Components != components)
        {
            return false;
        }

        var count = (long)information.Size.Width * information.Size.Height;
        if (count > ImageHeader.MaxPixels || !JpegImageDecoder.IsPlausibleSize(information, jpeg.Length))
        {
            return false;
        }

        var planes = new PooledBuffer(information.ByteCount);
        try
        {
            var span = planes.GetSpan(information.ByteCount)[..information.ByteCount];
            _ = JpegPdfImages.Decode(jpeg, span, JpegPdfColorTransform.Automatic, JpegPdfReadMode.Compatible, cancellationToken);
            FromPlanes(span, components, (int)count, ref pixels);
            size = new(information.Size.Width, information.Size.Height, components);
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            return false;
        }
        finally
        {
            planes.Dispose();
        }
    }

    /// <summary>Resizes pixels with the host's resampler.</summary>
    /// <param name="codec">The host image codec.</param>
    /// <param name="source">The source pixels.</param>
    /// <param name="size">Their dimensions and layout.</param>
    /// <param name="targetWidth">The target width.</param>
    /// <param name="targetHeight">The target height.</param>
    /// <param name="output">Receives the target pixels.</param>
    /// <returns>True when the host resampled the pixels.</returns>
    internal static bool HostResample(IPdfImageCodec codec, ReadOnlySpan<byte> source, PixelSize size, int targetWidth, int targetHeight, ref PooledBuffer output)
    {
        var bytes = PixelBytes(size.Components);
        if (size.Width == targetWidth && size.Height == targetHeight)
        {
            output.Write(source[..(size.Width * size.Height * bytes)]);
            return true;
        }

        var length = checked(targetWidth * targetHeight * bytes);
        if (!codec.Resample(source, Layout(size), targetWidth, targetHeight, output.GetSpan(length)))
        {
            return false;
        }

        output.Advance(length);
        return true;
    }

    /// <summary>Copies 8-bit component planes into pixels: grey as is, three planes interleaved to RGBX.</summary>
    /// <param name="planes">The planes, one after another.</param>
    /// <param name="components">One for grey, three for RGB.</param>
    /// <param name="pixelCount">The pixels.</param>
    /// <param name="pixels">Receives the pixels.</param>
    private static void FromPlanes(ReadOnlySpan<byte> planes, int components, int pixelCount, ref PooledBuffer pixels)
    {
        if (components == 1)
        {
            pixels.Write(planes[..pixelCount]);
            return;
        }

        var red = planes[..pixelCount];
        var green = planes.Slice(pixelCount, pixelCount);
        var blue = planes.Slice(pixelCount * Blue, pixelCount);
        var target = pixels.GetSpan(pixelCount * RgbxBytes);
        for (var i = 0; i < pixelCount; i++)
        {
            var pixel = target.Slice(i * RgbxBytes, RgbxBytes);
            pixel[0] = red[i];
            pixel[1] = green[i];
            pixel[Blue] = blue[i];
            pixel[RgbBytes] = Opaque;
        }

        pixels.Advance(pixelCount * RgbxBytes);
    }

    /// <summary>Describes the optimizer's gray or RGBX pixels.</summary>
    /// <param name="size">The dimensions and component count.</param>
    /// <returns>The equivalent image codec layout.</returns>
    private static PdfImagePixelLayout Layout(PixelSize size) =>
        new(size.Width, size.Height, size.Components == 1 ? PdfImagePixelFormat.Gray8 : PdfImagePixelFormat.Rgb888x);
}
