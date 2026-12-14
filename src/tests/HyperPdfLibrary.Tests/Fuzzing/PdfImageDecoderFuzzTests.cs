// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;
using HyperPdfLibrary.Tests.Graphics.Jpeg;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks stream and inline decoding, native gray output and masks on the same input samples.</summary>
public sealed class PdfImageDecoderFuzzTests
{
    /// <summary>The narrowest and shortest raw image with more declared bytes than a thousand.</summary>
    private const int SmallestShortSide = 32;

    /// <summary>The widest and tallest generated raw image.</summary>
    private const int LargestSide = 128;

    /// <summary>The most sample bytes generated, fewer than the largest image needs.</summary>
    private const int MostBytes = 16;

    /// <summary>The declared bytes each sample byte may stand for.</summary>
    private const int Shortfall = 1000;

    /// <summary>A missing colour space defaults to gray for both row providers and complete sample planes.</summary>
    [Test]
    public void MissingSpaceUsesGray() => Gen.Byte.Sample(static value =>
    {
        var header = new ImageHeader(1, 1, ImageHeader.DefaultBits, false, false, null, null, null);
        var pools = new ScratchPools();
        try
        {
            byte[] sample = [value];
            var rows = PdfImageDecoder.DecodeRows(header, new SpanImageRows(sample, 1), pools);
            var complete = PdfImageDecoder.DecodeSamples(header, sample, pools);
            return rows.Pixels.SequenceEqual(FixTestHelpers.Bgra(value, value, value)) && complete.Pixels.SequenceEqual(rows.Pixels);
        }
        finally
        {
            pools.Close();
        }
    });

    /// <summary>Unknown filters never paint their encoded bytes; damaged sources fail without caching memory exhaustion.</summary>
    [Test]
    public void UnreadableSourcesGiveNoPixels() => Gen.Byte.Sample(static value =>
    {
        using var damaged = new InvalidDataReadStream([value]);
        using var source = new StreamPdfByteSource(damaged);
        using var store = FixTestHelpers.Store();
        foreach (var owner in new[] { store, null })
        {
            var dict = new PdfDictionary(owner);
            dict.Add(KnownName.Width, PdfValue.FromInteger(1));
            dict.Add(KnownName.Height, PdfValue.FromInteger(1));
            if (PdfImageDecoder.Decode(new(dict, source, 0, 1, default, false)) is not null)
            {
                return false;
            }

            dict.Add(KnownName.Filter, PdfValue.FromName(KnownName.Page));
            if (PdfImageDecoder.Decode(new(dict, [value]))?.UnsupportedCodec != PdfImageCodec.Unknown
                || PdfImageDecoder.DecodeInline(dict, [value], null)?.UnsupportedCodec != PdfImageCodec.Unknown)
            {
                return false;
            }
        }

        var memory = new InsufficientMemoryException();
        return PdfImageDecoder.IsUnreadable(new InvalidDataException(), false) && PdfImageDecoder.IsUnreadable(new ArgumentException(), true)
            && PdfImageDecoder.IsUnreadable(memory, true) && !PdfImageDecoder.IsUnreadable(memory, false) && !PdfImageDecoder.IsUnreadable(new IOException(), true);
    });

    /// <summary>Only the final filter's parameters control a JPEG inside an ASCII hex stream.</summary>
    /// <param name="cancellationToken">Cancels filter and image decoding.</param>
    [Test]
    public void ChainedFilterParametersFollowTheJpeg(CancellationToken cancellationToken) => Gen.Byte.Sample(value =>
    {
        using var store = FixTestHelpers.Store();
        var dict = new PdfDictionary(store);
        dict.Add(KnownName.Width, PdfValue.FromInteger(JpegTestEncoder.BlockSide));
        dict.Add(KnownName.Height, PdfValue.FromInteger(JpegTestEncoder.BlockSide));
        dict.Add(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
        dict.Add(KnownName.Filter, FixTestHelpers.Array(FixTestHelpers.Name(KnownName.ASCIIHexDecode), FixTestHelpers.Name(KnownName.DCTDecode)));
        var parameters = FixTestHelpers.Dictionary(KnownName.ColorTransform, PdfValue.FromInteger(0));
        dict.Add(KnownName.DecodeParms, FixTestHelpers.Array(default(PdfValue), PdfValue.FromDictionary(parameters)));
        var jpeg = JpegTestEncoder.Encode(new(1, 1, 1, 0, 0), [value]);
        var encoded = Encoding.ASCII.GetBytes($"{Convert.ToHexString(jpeg)}>");
        var result = PdfImageDecoder.DecodeInline(dict, encoded, null, cancellationToken);
        return result is { UnsupportedCodec: PdfImageCodec.None } && result.Pixels[0] == value && result.Pixels[^1] == byte.MaxValue;
    });

    /// <summary>The convenience overloads use the same resource dictionary for inline and stream pixels.</summary>
    [Test]
    public void ResourceOverloadsAgree() => Gen.Byte.Sample(static value =>
    {
        var dict = Dictionary(1, 1, KnownName.DeviceGray);
        var resources = new PdfDictionary(null);
        var stream = PdfImageDecoder.Decode(new(dict, [value]), resources);
        var inline = PdfImageDecoder.DecodeInline(dict, [value], resources);
        return stream is { Pixels: [var blue, var green, var red, byte.MaxValue] }
            && red == value && green == value && blue == value && inline is not null && inline.Pixels.SequenceEqual(stream.Pixels);
    });

    /// <summary>All raw decoding entry points agree on the gray sample. Compact decoding keeps only the gray byte.</summary>
    /// <param name="cancellationToken">Cancels stream decoding.</param>
    [Test]
    public void RawGrayAgreesAcrossEntryPoints(CancellationToken cancellationToken) => Gen.Byte.Sample(value =>
    {
        var dict = Dictionary(1, 1, KnownName.DeviceGray);
        var resources = new PdfDictionary(null);
        resources.Add(KnownName.ColorSpace, PdfValue.FromDictionary(new(null)));
        var image = new PdfStream(dict, [value]);
        var header = ImageHeader.FromXObject(dict)!.Value;
        byte[] bgra = [value, value, value, byte.MaxValue];
        PdfImageData?[] regular =
        [
            PdfImageDecoder.Decode(image), PdfImageDecoder.Decode(image, resources, cancellationToken), PdfImageDecoder.DecodeInline(dict, [value], resources, cancellationToken),
            PdfImageDecoder.DecodeStream(image, ImageRole.Image, null), PdfImageDecoder.DecodeSamples(header, [value]),
        ];
        PdfImageData?[] compact =
        [
            PdfImageDecoder.DecodeCompact(image), PdfImageDecoder.DecodeCompact(image, resources), PdfImageDecoder.DecodeCompact(image, 0, cancellationToken),
            PdfImageDecoder.DecodeCompact(image, null), PdfImageDecoder.DecodeCompact(image, new(null)),
            PdfImageDecoder.DecodeCompact(image, 0, null, cancellationToken), PdfImageDecoder.DecodeCompact(image, 0, null, IccRendering.Default, cancellationToken),
            PdfImageDecoder.DecodeFitting(image, 1, 1, cancellationToken),
        ];
        return Array.TrueForAll(regular, item => item is { IsGray: false } && item.Pixels.SequenceEqual(bgra))
            && Array.TrueForAll(compact, item => item is { IsGray: true, Pixels: [var gray] } && gray == value);
    });

    /// <summary>Soft or stencil masks multiply a white image by their coverage. A differently sized mask must be applied after decoding.</summary>
    /// <param name="cancellationToken">Cancels mask and colour decoding.</param>
    [Test]
    public void MaskAndBoxReduction(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample((seed, soft, same) =>
    {
        const int side = 4;
        var dict = Dictionary(side, side, KnownName.DeviceRGB);
        var maskSide = same ? side : 1;
        var mask = Dictionary(maskSide, maskSide, KnownName.DeviceGray);
        var alpha = soft ? seed : (byte)((seed & 1) * byte.MaxValue);
        var maskData = soft ? Enumerable.Repeat(alpha, maskSide * maskSide).ToArray() : Enumerable.Repeat((byte)~alpha, maskSide).ToArray();
        dict.Add(soft ? KnownName.SMask : KnownName.Mask, PdfValue.FromStream(new(mask, maskData)));
        var image = new PdfStream(dict, Enumerable.Repeat(byte.MaxValue, side * side * 0x03).ToArray());
        foreach (var levels in new[] { 0, 1 })
        {
            var result = PdfImageDecoder.DecodeCompact(image, new ImageLevels(0, levels), new(null, IccRendering.Default), cancellationToken);
            var reduced = levels > 0 && same;
            if (result is null || result.IsBoxReduced != reduced || result.Width != (reduced ? side / sizeof(ushort) : side) || result.Pixels.AsSpan().ContainsAnyExcept(alpha))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Decoding a colour key compares raw samples before colour conversion or area averaging.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void KeyedPixelsBecomeTransparent(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        var dict = Dictionary(sizeof(ushort), 1, KnownName.DeviceRGB);
        dict.Add(KnownName.Mask, FixTestHelpers.Numbers(seed, seed, seed, seed, seed, seed));
        var other = (byte)~seed;
        var image = new PdfStream(dict, [seed, seed, seed, other, other, other]);
        var full = PdfImageDecoder.Decode(image, null, cancellationToken);
        var reduced = PdfImageDecoder.DecodeCompact(image, new ImageLevels(0, 1), new(null, IccRendering.Default), cancellationToken);
        return full is { Pixels: [0, 0, 0, 0, var b, var g, var r, byte.MaxValue] } && b == other && g == other && r == other
            && reduced is { Width: 1, Pixels: [var rb, var rg, var rr, var alpha] } && rb == rg && rg == rr && Math.Abs((rb * sizeof(ushort)) - other) <= 1
            && Math.Abs((alpha * sizeof(ushort)) - byte.MaxValue) <= 1;
    });

    /// <summary>Raw samples that hold under a thousandth of the declared rows are refused; anything longer is decoded at the declared size.</summary>
    [Test]
    public void FarTooShortSamplesAreRefused() =>
        Gen.Select(Gen.Int[SmallestShortSide, LargestSide], Gen.Int[SmallestShortSide, LargestSide], Gen.Byte.Array[0, MostBytes]).Sample(static (width, height, data) =>
        {
            var result = PdfImageDecoder.Decode(new(Dictionary(width, height, KnownName.DeviceGray), data));
            return width * height / Shortfall > data.Length ? result is null : result is not null && result.Width == width && result.Height == height;
        });

    /// <summary>Creates an unfiltered byte-sample image dictionary.</summary>
    /// <param name="width">The pixel width.</param>
    /// <param name="height">The pixel height.</param>
    /// <param name="space">The device space.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Dictionary(int width, int height, KnownName space)
    {
        var dict = FixTestHelpers.Dictionary(KnownName.Width, PdfValue.FromInteger(width));
        dict.Add(KnownName.Height, PdfValue.FromInteger(height));
        dict.Add(KnownName.ColorSpace, PdfValue.FromName(space));
        return dict;
    }
}
