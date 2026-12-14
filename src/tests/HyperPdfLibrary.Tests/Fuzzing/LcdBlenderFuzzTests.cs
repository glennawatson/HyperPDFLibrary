// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks subpixel text compositing against a five-stripe convolution with separate red, green and blue coverage.</summary>
public sealed class LcdBlenderFuzzTests
{
    /// <summary>Blank glyph stripes leave the backdrop untouched, regardless of its colour.</summary>
    [Test]
    public void BlankStripesPreserveBackdrop() => Gen.UInt.Sample(static pixel =>
    {
        uint[] row = [pixel];
        LcdBlender.Blend(row, new byte[LcdBlender.Stripes], [], uint.MaxValue, CoverageTables.Sharp);
        return row[0] == pixel;
    });

    /// <summary>White text on transparent pixels produces the filtered coverage of each channel and a valid premultiplied alpha.</summary>
    [Test]
    public void WhiteStripesMatchConvolution() => Gen.Select(Gen.Byte.Array[0, byte.MaxValue], Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (stripes, alpha, masked, sharp) =>
    {
        var pixels = new uint[stripes.Length / LcdBlender.Stripes];
        var mask = masked ? new byte[pixels.Length] : [];
        mask.AsSpan().Fill(alpha);
        var table = sharp ? CoverageTables.Sharp : null;
        LcdBlender.Blend(pixels, stripes, mask, alpha * 0x01010101U, table);
        for (var i = 0; i < pixels.Length; i++)
        {
            var channels = 0U;
            var largest = 0;
            for (var channel = 0; channel < LcdBlender.Stripes; channel++)
            {
                var at = (i * LcdBlender.Stripes) + channel;
                var sum = 0;
                for (var stripe = Math.Max(0, at - sizeof(ushort)); stripe < Math.Min(stripes.Length, at + LcdBlender.Stripes); stripe++)
                {
                    sum += stripes[stripe] * (LcdBlender.Stripes - Math.Abs(stripe - at));
                }

                var cover = (sum + sizeof(uint)) / (LcdBlender.Stripes * LcdBlender.Stripes);
                cover = table is null ? cover : table[cover];
                if (masked)
                {
                    cover = (int)Math.Round(cover * alpha / (double)byte.MaxValue);
                }

                var value = (int)Math.Round(cover * alpha / (double)byte.MaxValue);
                largest = Math.Max(largest, value);
                channels = (channels << 0x08) | (uint)value;
            }

            if (pixels[i] != (channels | ((uint)largest << 0x18)))
            {
                return false;
            }
        }

        return true;
    });
}
