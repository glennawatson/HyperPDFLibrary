// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>Reads the sizes and samples of the JPEG 2000 benchmark pages.</summary>
internal static partial class HyperPdfJpxPages
{
    /// <summary>The bits per sample of the pages.</summary>
    internal const int SampleBits = 8;

    /// <summary>The components of the pages.</summary>
    internal const int Rgb = 3;

    /// <summary>Reads a page's size into a DeviceRGB image header.</summary>
    /// <param name="data">The JP2 file.</param>
    /// <returns>The header.</returns>
    internal static ImageHeader HeaderOf(byte[] data)
    {
        var size = Jpeg2000Decoder.GetFileMetadata(data, CancellationToken.None).Size;
        return new(size.Width, size.Height, SampleBits, false, false, PdfColorSpace.DeviceRgb, null, null);
    }

    /// <summary>Decodes a lossless 8-bit RGB page to interleaved RGB samples.</summary>
    /// <param name="data">The JP2 file.</param>
    /// <param name="size">The page size.</param>
    /// <returns>The samples, three bytes a pixel.</returns>
    internal static byte[] RgbSamples(byte[] data, ImageSize size)
    {
        var planes = new Jpeg2000ComponentPlane[Rgb];
        var decoded = new int[Jpeg2000Decoder.GetPlanarInformation(data, planes, CancellationToken.None).SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(data, decoded, CancellationToken.None);
        var pixels = size.Width * size.Height;
        var samples = new byte[pixels * Rgb];
        for (var c = 0; c < Rgb; c++)
        {
            var plane = decoded.AsSpan(planes[c].SampleOffset, pixels);
            for (var i = 0; i < pixels; i++)
            {
                samples[(i * Rgb) + c] = (byte)plane[i];
            }
        }

        return samples;
    }
}
