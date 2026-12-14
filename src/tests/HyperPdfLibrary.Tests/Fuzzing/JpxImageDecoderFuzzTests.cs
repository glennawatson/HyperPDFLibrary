// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Tests.Graphics;
using static HyperPdfLibrary.Tests.Graphics.IccTestProfileBuilder;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks JPEG 2000 channel selection, pixel conversion and image masks using lossless JP2 files.</summary>
public sealed class JpxImageDecoderFuzzTests
{
    /// <summary>Implicit opacity needs a separate channel after at least one colour channel.</summary>
    [Test]
    public void ImplicitOpacityUsesTheLastChannel() => Gen.Byte.Sample(static seed =>
    {
        foreach (var channels in new[] { 1, sizeof(ushort) + seed })
        {
            foreach (var opacity in Enum.GetValues<Jpeg2000AlphaAssociation>())
            {
                var order = JpxImageDecoder.ImplicitChannels(channels, opacity);
                var hasAlpha = channels > 1 && opacity != Jpeg2000AlphaAssociation.None;
                var count = hasAlpha ? channels - 1 : channels;
                if (!order.Colours.SequenceEqual(Enumerable.Range(0, count)) || order.Opacity != (hasAlpha ? count : -1))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Only a usable ICC profile with enough channels can take precedence over the declared file space.</summary>
    /// <param name="cancellationToken">Cancels reading the generated JP2 file.</param>
    [Test]
    public void ColourBoxesChooseTheBestUsableProfile(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        const int rgbChannels = 3;
        var size = JpxImageDecoderTests.Size;
        var gray = Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", GammaCurve(1)));
        var packed = new Jpeg2000PackedLayout(size, 1, ImageHeader.DefaultBits);
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = 0, TileSize = size };
        var fallback = new ArrayBufferWriter<byte>();
        var fileOptions = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Automatic, Jpeg2000AlphaAssociation.None, default);
        Jpeg2000Encoder.EncodePackedJpx(new byte[size.Width * size.Height], packed, options, fileOptions, fallback, cancellationToken);
        var file = fallback.WrittenSpan.ToArray();
        var lab = Profile(Version4, "Lab ", "Lab ", new Tag("A2B0", Lut8(rgbChannels, sizeof(ushort), static channels => channels)));
        foreach (var method in new byte[] { 0x02, 0x03 })
        {
            var single = AddHeaderBox(file, "colr"u8, [method, 0, 1, .. gray]);
            var competing = AddHeaderBox(single, "colr"u8, [method, 0, 0, .. gray]);
            var wide = AddHeaderBox(competing, "colr"u8, [method, 1, 1, .. lab]);
            var invalid = (byte[])gray.Clone();
            invalid[FileSignatureOffset] = (byte)(seed & 0x1F);
            var all = AddHeaderBox(wide, "colr"u8, [method, 1, 1, .. invalid]);
            var metadata = Jpeg2000Decoder.GetFileMetadata(all, cancellationToken);
            var planes = new Jpeg2000ComponentPlane[1];
            var layout = Jpeg2000Decoder.GetPlanarInformation(all, planes, 0, cancellationToken);
            var plan = JpxImageDecoder.PlanLayout(default, metadata, planes, layout, 0, cancellationToken);
            if (plan?.ColorSpace is not IccBasedColorSpace || plan.Channels is not [0]
                || JpxImageDecoder.PlanLayout(default, default, planes, layout, 0, cancellationToken) is not null
                || JpxImageDecoder.PlanLayout(default, metadata, [], layout, 0, cancellationToken) is not null
                || JpxImageDecoder.PlanLayout(default, metadata, planes, layout with { SampleCount = int.MaxValue }, 0, cancellationToken) is not null)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Implicit opacity follows the colour planes, while explicit definitions select the named whole-image channel.</summary>
    /// <param name="cancellationToken">Cancels reading the file metadata.</param>
    [Test]
    public void ChannelDefinitionsChooseWholeImageOpacity(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        var size = JpxImageDecoderTests.Size;
        var source = JpxImageDecoderTests.Encode(new byte[size.Width * size.Height * 0x03], 0x03, 0, Jpeg2000AlphaAssociation.None, cancellationToken);
        var header = new ImageHeader(1, 1, ImageHeader.DefaultBits, false, false, PdfColorSpace.DeviceGray, null, null);
        var planes = new Jpeg2000ComponentPlane[0x03];
        var layout = Jpeg2000Decoder.GetPlanarInformation(source, planes, 0, cancellationToken);
        var noDefinition = Jpeg2000Decoder.GetFileMetadata(source, cancellationToken);
        if (JpxImageDecoder.PlanLayout(header, noDefinition, planes, layout, 1, cancellationToken)?.Opacity != 1)
        {
            return false;
        }

        foreach (var kind in new[] { 0, 1, sizeof(ushort), ushort.MaxValue })
        {
            foreach (var association in new[] { 0, 1 })
            {
                byte[] def = [0, 1, 0, (byte)(seed % planes.Length), (byte)(kind >> 0x08), (byte)kind, 0, (byte)association];
                var file = AddHeaderBox(source, "cdef"u8, def);
                var metadata = Jpeg2000Decoder.GetFileMetadata(file, cancellationToken);
                var plan = JpxImageDecoder.PlanLayout(header, metadata, planes, layout, 1, cancellationToken);
                var expected = kind == 0 && association != 0 ? -1 : 1;
                if (association == 0 && kind is 1 or sizeof(ushort))
                {
                    expected = def[0x03];
                }

                if (plan?.Opacity != expected)
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Colour declarations apply only when enough colour channels exist; the fallback is chosen by channel count.</summary>
    [Test]
    public void ColourDeclarationsRequireEnoughChannels() => Gen.Byte.Sample(static seed =>
    {
        const int rgb = 3;
        const int cmyk = 4;
        foreach (var count in Enumerable.Range(1, cmyk + 1))
        {
            var colours = Enumerable.Range(seed, count).ToArray();
            foreach (var code in new uint[] { 0x0C, 0x0E, 0x10, 0x11, 0x12, 0x14, 0x15, 0x18, uint.MaxValue })
            {
                var selected = JpxImageDecoder.SelectDeclared(code, null, colours, default, []);
                var components = count == rgb || code is 0x0E or 0x10 or 0x12 or 0x14 or 0x15 or 0x18 ? rgb : cmyk;
                if (count < rgb || code == 0x11)
                {
                    components = 1;
                }

                var mode = count < rgb ? JpxImageDecoder.PlanMode.Channels : code switch
                {
                    0x0E => JpxImageDecoder.PlanMode.Lab,
                    0x12 or 0x18 => JpxImageDecoder.PlanMode.LumaChroma,
                    _ => JpxImageDecoder.PlanMode.Channels,
                };
                if (selected.ColorSpace.Components != components || selected.Mode != mode || selected.Extended != (count >= rgb && code == 0x18)
                    || !selected.Channels.AsSpan().SequenceEqual(colours.AsSpan(0, components)))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Raw data implies luma and chroma only for full-sized luma and two reduced chroma planes.</summary>
    /// <param name="cancellationToken">Cancels creation and reading of the test file.</param>
    [Test]
    public void RawSamplingSelectsLumaAndChroma(CancellationToken cancellationToken) => Gen.Byte.Sample(
        seed =>
    {
        const int rgb = 3;
        var size = JpxImageDecoderTests.Size;
        var bytes = JpxImageDecoderTests.Encode(new byte[size.Width * size.Height * rgb], rgb, 0, Jpeg2000AlphaAssociation.None, cancellationToken);
        var metadata = Jpeg2000Decoder.GetFileMetadata(bytes, cancellationToken);
        var planes = new Jpeg2000ComponentPlane[rgb];
        _ = Jpeg2000Decoder.GetPlanarInformation(bytes, planes, 0, cancellationToken);
        var reduced = 1 + 1 + seed;
        foreach (var flags in Enumerable.Range(0, 1 << sizeof(int)))
        {
            planes[0] = planes[0] with { HorizontalSampling = (flags & 1) != 0 ? reduced : 1, VerticalSampling = (flags & 0x02) != 0 ? reduced : 1 };
            planes[1] = planes[1] with { HorizontalSampling = (flags & 0x04) != 0 ? reduced : 1 };
            planes[^1] = planes[^1] with { VerticalSampling = (flags & 0x08) != 0 ? reduced : 1 };
            var plan = JpxImageDecoder.SelectDeclared(null, null, [0, 1, rgb - 1], metadata, planes);
            if ((plan.Mode == JpxImageDecoder.PlanMode.LumaChroma) != (flags == 0x0C))
            {
                return false;
            }
        }

        return JpxImageDecoder.SelectDeclared(null, null, [0], metadata, planes).ColorSpace == PdfColorSpace.DeviceGray;
    },
        iter: sizeof(int));

    /// <summary>Both allocation bounds apply independently and large pixel extents cannot wrap back into the allowed range.</summary>
    [Test]
    public void PackedAndPlanarBuffersMustBothFit() => Gen.Byte.Sample(static seed =>
    {
        const int limit = (int)(ImageHeader.MaxDecodedBytes / sizeof(int));
        var over = limit + 1 + seed;
        return JpxImageDecoder.FitsOutput(limit, limit) && !JpxImageDecoder.FitsOutput(over, seed) && !JpxImageDecoder.FitsOutput(seed, over)
            && !JpxImageDecoder.FitsOutput((long)int.MaxValue * int.MaxValue, seed);
    });

    /// <summary>Opaque and straight-alpha conversions use identical colours before multiplying by the soft mask.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    [Test]
    public void EmbeddedOpacityScalesConvertedChannels(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Byte).Sample(
        (level, alpha) =>
        {
            var size = JpxImageDecoderTests.Size;
            var count = size.Width * size.Height;
            var pools = new ScratchPools();
            try
            {
                foreach (var color in new[] { Jpeg2000ColorSpace.Srgb, Jpeg2000ColorSpace.Sycc, Jpeg2000ColorSpace.ExtendedSycc, Jpeg2000ColorSpace.CieLab })
                {
                    var samples = new byte[count * sizeof(uint)];
                    for (var i = 0; i < count; i++)
                    {
                        var pixel = samples.AsSpan(i * sizeof(uint), sizeof(uint));
                        pixel[0] = level;
                        pixel[1] = (byte)(level + i);
                        pixel[sizeof(ushort)] = (byte)~level;
                        pixel[^1] = alpha;
                    }

                    var file = new Jpeg2000FileOptions(color, Jpeg2000AlphaAssociation.Straight, default);
                    var layout = new Jpeg2000PackedLayout(size, sizeof(uint), ImageHeader.DefaultBits);
                    var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = 0, TileSize = size };
                    var output = new ArrayBufferWriter<byte>();
                    Jpeg2000Encoder.EncodePackedJpx(samples, in layout, in options, in file, output, cancellationToken);
                    var bytes = output.WrittenSpan;
                    var header = new ImageHeader(1, 1, 0, false, false, null, null, null);
                    var opaque = JpxImageDecoder.Decode(header, bytes, 0, 0, pools, cancellationToken);
                    var masked = JpxImageDecoder.Decode(header, bytes, 1, 0, pools, cancellationToken);
                    if (opaque is null || masked is null || opaque.Width != size.Width || masked.Height != size.Height)
                    {
                        return false;
                    }

                    for (var i = 0; i < opaque.Pixels.Length; i++)
                    {
                        var expected = (byte)(((opaque.Pixels[i] * alpha) + (byte.MaxValue / sizeof(ushort))) / byte.MaxValue);
                        if (masked.Pixels[i] != expected)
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
        },
        iter: sizeof(uint));

    /// <summary>Stencil thresholding and palette indices preserve their raw values. A mismatched RGB dictionary cannot create missing channels.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    [Test]
    public void SingleComponentStencilAndPalette(CancellationToken cancellationToken) => Gen.Byte.Sample(
        seed =>
        {
            var size = JpxImageDecoderTests.Size;
            var samples = Enumerable.Range(0, size.Width * size.Height).Select(i => (byte)(seed + i)).ToArray();
            var bytes = JpxImageDecoderTests.Encode(samples, 1, 0, Jpeg2000AlphaAssociation.None, cancellationToken);
            var pools = new ScratchPools();
            try
            {
                var header = new ImageHeader(size.Width, size.Height, ImageHeader.DefaultBits, false, true, PdfColorSpace.DeviceRgb, null, null);
                if (JpxImageDecoder.Decode(header, bytes, 0, 0, pools, cancellationToken) is not null || JpxImageDecoder.Decode(header, [seed], 0, 0, pools, cancellationToken) is not null)
                {
                    return false;
                }

                var mask = JpxImageDecoder.Decode(header with { IsStencil = true, ColorSpace = null }, bytes, 0, 1, pools, cancellationToken);
                var palette = new IndexedColorSpace(PdfColorSpace.DeviceGray, 1, [0, byte.MaxValue]);
                var indexed = JpxImageDecoder.Decode(header with { ColorSpace = palette, Decode = [1, 0] }, bytes, 1, 0, pools, cancellationToken);
                if (mask is not { IsStencilMask: true } || indexed is null || mask.Width != size.Width || mask.Height != size.Height)
                {
                    return false;
                }

                for (var i = 0; i < samples.Length; i++)
                {
                    var gray = samples[i] == 0 ? (byte)0 : byte.MaxValue;
                    if (mask.Pixels[i] != (samples[i] <= byte.MaxValue / sizeof(ushort) ? byte.MaxValue : 0)
                        || indexed.Pixels[i * sizeof(uint)] != gray || indexed.Pixels[((i + 1) * sizeof(uint)) - 1] != byte.MaxValue)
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
        },
        iter: sizeof(uint));

    /// <summary>Adds one child at the end of the JP2 header, leaving the codestream unchanged.</summary>
    /// <param name="file">A file written by the test encoder.</param>
    /// <param name="kind">The four-byte box type.</param>
    /// <param name="data">The box payload.</param>
    /// <returns>The file including the new box.</returns>
    private static byte[] AddHeaderBox(byte[] file, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> data)
    {
        var start = file.AsSpan().IndexOf("jp2h"u8) - sizeof(uint);
        var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(start));
        var end = start + length;
        var extra = sizeof(ulong) + data.Length;
        var copy = new byte[file.Length + extra];
        file.AsSpan(0, end).CopyTo(copy);
        BinaryPrimitives.WriteInt32BigEndian(copy.AsSpan(start), length + extra);
        BinaryPrimitives.WriteInt32BigEndian(copy.AsSpan(end), extra);
        kind.CopyTo(copy.AsSpan(end + sizeof(uint)));
        data.CopyTo(copy.AsSpan(end + sizeof(ulong)));
        file.AsSpan(end).CopyTo(copy.AsSpan(end + extra));
        return copy;
    }
}
