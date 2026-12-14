// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks compact gray decoding against individual samples, including padding bits and colour tables.</summary>
public sealed class GrayImagesFuzzTests
{
    /// <summary>Each gray pixel comes from its own packed bits or palette index; the unused bits at row ends are ignored.</summary>
    [Test]
    public void PackedRowsMatchTheirSamples() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, reversed) =>
    {
        const int bitsPerByte = 8;
        var palette = Enumerable.Range(0, byte.MaxValue + 1).Select(static i => (byte)(byte.MaxValue - i)).ToArray();
        var indexed = new IndexedColorSpace(PdfColorSpace.DeviceGray, byte.MaxValue, palette);
        var pools = new ScratchPools();
        try
        {
            foreach (var space in new[] { PdfColorSpace.DeviceGray, indexed })
            {
                foreach (var bits in new[] { 1, sizeof(ushort), sizeof(uint), bitsPerByte })
                {
                    foreach (var width in new[] { bitsPerByte, bitsPerByte + 1 + (seed % bitsPerByte) })
                    {
                        var max = (1 << bits) - 1;
                        var header = new ImageHeader(width, sizeof(ushort), bits, false, reversed, space, reversed ? [space == indexed ? max : 1, 0] : null, null);
                        var unpacker = new SampleUnpacker(bits, 1, header.GetDecode(), space, null);
                        var packed = Enumerable.Range(0, header.RowBytes * header.Height).Select(i => (byte)(seed + i)).ToArray();
                        var output = GrayImages.TryDecode(header, space, unpacker, packed, pools);
                        if (output is not { IsGray: true } || output.Interpolate != reversed || output.Pixels.Length != width * header.Height)
                        {
                            return false;
                        }

                        for (var i = 0; i < output.Pixels.Length; i++)
                        {
                            var bit = i % width * bits;
                            var source = packed[((i / width) * header.RowBytes) + (bit / bitsPerByte)];
                            var raw = (source >> (bitsPerByte - bits - (bit % bitsPerByte))) & max;
                            var value = reversed ? max - raw : raw;
                            var expected = space == indexed ? palette[value] : value * byte.MaxValue / max;
                            if (output.Pixels[i] != expected)
                            {
                                return false;
                            }
                        }

                        var streamed = GrayImages.TryDecodeRows(header, space, unpacker, new BufferedRows(packed, header.RowBytes), pools);
                        if (bits == 1 ? streamed is not null : streamed is null || !streamed.Pixels.SequenceEqual(output.Pixels))
                        {
                            return false;
                        }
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

    /// <summary>Colour-keyed images, colour palettes and multi-component samples decline compact decoding without reading the rows.</summary>
    [Test]
    public void RejectsNonGrayOrKeyedSamples() => Gen.Byte.Sample(static seed =>
    {
        var pools = new ScratchPools();
        try
        {
            var rgb = PdfColorSpace.DeviceRgb;
            var nonzero = (byte)(1 + (seed % byte.MaxValue));
            PdfColorSpace[] spaces = [rgb, new IndexedColorSpace(rgb, 0, [nonzero, 0, 0]), new IndexedColorSpace(rgb, 0, [0, nonzero, 0]), PdfColorSpace.DeviceGray];
            foreach (var space in spaces)
            {
                var key = space == PdfColorSpace.DeviceGray ? new[] { 0, (int)seed } : null;
                var header = new ImageHeader(1, 1, ImageHeader.DefaultBits, false, false, space, null, key);
                var unpacker = new SampleUnpacker(header.BitsPerComponent, space.Components, header.GetDecode(), space, key);
                if (GrayImages.TryDecode(header, space, unpacker, [], pools) is not null
                    || GrayImages.TryDecodeRows(header, space, unpacker, new SpanImageRows([], header.RowBytes), pools) is not null)
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            pools.Close();
        }
    });

    /// <summary>Supplies packed rows through the temporary buffer rented by a streaming decoder.</summary>
    /// <param name="data">The packed pixels.</param>
    /// <param name="stride">The bytes per row.</param>
    internal sealed class BufferedRows(byte[] data, int stride) : IImageRows
    {
        /// <inheritdoc/>
        public bool UsesBuffer => true;

        /// <inheritdoc/>
        public ReadOnlySpan<byte> GetRow(int y, Span<byte> buffer)
        {
            data.AsSpan(y * stride, stride).CopyTo(buffer);
            return buffer[..stride];
        }
    }
}
