// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares streamed colour reduction with a full image masked before area averaging.</summary>
public sealed class ReducedColorDecoderFuzzTests
{
    /// <summary>Both row providers agree with a full decode at odd dimensions, with and without a colour key, matte and soft mask.</summary>
    /// <param name="cancellationToken">Cancels the reference reduction.</param>
    [Test]
    public void MaskedReductionMatchesFullImage(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample((seed, alpha, buffered) =>
    {
        const int side = 5;
        var space = PdfColorSpace.DeviceRgb;
        var source = new byte[side * side * space.Components];
        var coverage = new byte[side * side];
        for (var i = 0; i < coverage.Length; i++)
        {
            coverage[i] = (byte)(alpha + i);
            var at = i * space.Components;
            source[at] = (byte)(seed + i);
            source[at + 1] = seed;
            source[at + sizeof(ushort)] = alpha;
        }

        var pools = new ScratchPools();
        try
        {
            foreach (var keyed in new[] { false, true })
            {
                foreach (var masking in new[] { 0, 1, sizeof(ushort) })
                {
                    var key = keyed ? new int[] { seed, seed, seed, seed, alpha, alpha } : null;
                    var header = new ImageHeader(side, side, ImageHeader.DefaultBits, false, buffered, space, null, key)
                    {
                        AlphaPlane = masking == 0 ? null : coverage,
                        Matte = masking == sizeof(ushort) ? new(seed, seed, alpha) : null,
                        BoxLevels = 1 + (seed % 0x03),
                    };
                    var unpacker = new SampleUnpacker(header.BitsPerComponent, space.Components, header.GetDecode(), space, key);
                    var full = new byte[coverage.Length * sizeof(uint)];
                    space.ConvertRow(source, full, coverage.Length);
                    if (keyed)
                    {
                        full.AsSpan(0, sizeof(uint)).Clear();
                    }

                    var image = new PdfImageData(side, side, full, false, buffered, PdfImageCodec.None);
                    if (masking != 0)
                    {
                        var mask = new PdfImageData(side, side, coverage, true, false, PdfImageCodec.None);
                        image = ImageMasks.Apply(image, mask, header.Matte, pools);
                    }

                    var expected = ImageBoxReduction.Reduce(image, header.BoxLevels, cancellationToken);
                    var actual = buffered
                        ? ReducedColorDecoder.Decode(header, new GrayImagesFuzzTests.BufferedRows(source, header.RowBytes), space, unpacker, pools)
                        : ReducedColorDecoder.Decode(header, new SpanImageRows(source, header.RowBytes), space, unpacker, pools);
                    if (!actual.IsBoxReduced || actual.Width != expected.Width || actual.Height != expected.Height || actual.Interpolate != buffered
                        || !expected.Pixels.SequenceEqual(actual.Pixels))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        finally
        {
            pools.Close();
        }
    });
}
