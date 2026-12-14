// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks packed stencil expansion, mask resampling and premultiplication.</summary>
public sealed class ImageAlphaFuzzTests
{
    /// <summary>The leading width bits give coverage in most-significant-bit order for either stencil polarity.</summary>
    [Test]
    public void StencilPolarityAppliesToWholeAndPartialBytes() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (a, b) =>
    {
        const int bits = 8;
        byte[] packed = [a, b];
        foreach (var ones in new[] { true, false })
        {
            for (var width = 1; width <= packed.Length * bits; width++)
            {
                var pixels = new byte[width];
                ImageAlpha.ExpandStencilRow(packed, pixels, ones);
                for (var x = 0; x < width; x++)
                {
                    var set = (packed[x / bits] & (1 << (bits - 1 - (x % bits)))) != 0;
                    if (pixels[x] != (set == ones ? byte.MaxValue : 0))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    });

    /// <summary>A uniform mask remains uniform during mixed-axis, same-size, shrinking and enlarging resampling.</summary>
    [Test]
    public void UniformMaskAndPremultipliedOutput() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (pixel, alpha) =>
    {
        const int side = 3;
        var source = Enumerable.Repeat(alpha, side * side).ToArray();
        foreach (var height in new[] { 1, side, side + 1 })
        {
            foreach (var width in new[] { 1, side, side + 1 })
            {
                var output = new byte[width * height];
                ImageAlpha.ResamplePlane(source, side, side, output, width, height, CancellationToken.None);
                if (!Array.TrueForAll(output, b => b == alpha))
                {
                    return false;
                }
            }
        }

        const int opaqueBlock = 64;
        var factors = Enumerable.Repeat(byte.MaxValue, opaqueBlock + sizeof(uint)).ToArray();
        factors[^1] = 0;
        factors[^sizeof(ushort)] = alpha;
        var pixels = Enumerable.Repeat(pixel, factors.Length * sizeof(uint)).ToArray();
        ImageAlpha.Multiply(pixels, factors);
        for (var i = 0; i < pixels.Length; i++)
        {
            var scale = factors[i / sizeof(uint)];
            if (pixels[i] != (int)Math.Round(pixel * scale / (double)byte.MaxValue))
            {
                return false;
            }
        }

        return true;
    });
}
