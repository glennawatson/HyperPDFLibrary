// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks channel order, opacity and lookup tables across scalar and vector row conversion.</summary>
public sealed class PixelConverterFuzzTests
{
    /// <summary>The samples in an RGB pixel.</summary>
    private const int Channels = 3;

    /// <summary>Gray samples and a grayscale lookup table produce the same bytes.</summary>
    [Test]
    public void GrayLookupAndVectorPathsAgree() => FuzzInputs.Bytes.Sample(static gray =>
    {
        var lookup = new uint[PixelConverter.LookupSize];
        for (var sample = 0; sample < lookup.Length; sample++)
        {
            var unit = sample / (float)byte.MaxValue;
            lookup[sample] = PixelConverter.PackNative([unit, unit, unit]);
        }

        var expected = new byte[gray.Length * PixelConverter.BytesPerPixel];
        var actual = new byte[expected.Length];
        PixelConverter.LookupToBgra(gray, expected, gray.Length, lookup);
        PixelConverter.GrayToBgra(gray, actual, gray.Length, true);
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            return false;
        }

        actual.AsSpan().Clear();
        PixelConverter.GrayToBgra(gray, actual, gray.Length, false);
        return actual.AsSpan().SequenceEqual(expected) && PixelConverter.ToByte(float.NaN) == 0;
    });

    /// <summary>Red-first rows become opaque little-endian BGRA pixels even at the final, unaligned block.</summary>
    [Test]
    public void RgbRowUsesBgraOrder() => FuzzInputs.Bytes.Sample(static rgb =>
    {
        var count = rgb.Length / Channels;
        var expected = new byte[count * PixelConverter.BytesPerPixel];
        var actual = new byte[expected.Length];
        for (var i = 0; i < count; i++)
        {
            var samples = rgb.AsSpan(i * Channels, Channels);
            var pixel = PixelConverter.Pack(samples[0], samples[1], samples[^1]);
            BinaryPrimitives.WriteUInt32BigEndian(expected.AsSpan(i * PixelConverter.BytesPerPixel), PixelConverter.InNativeOrder(pixel, false));
        }

        PixelConverter.RgbToBgra(rgb, actual, count, false);
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            return false;
        }

        actual.AsSpan().Clear();
        PixelConverter.RgbToBgra(rgb, actual, count, true);
        return actual.AsSpan().SequenceEqual(expected);
    });
}
