// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares packed row averaging with an independent sum of individual source pixels.</summary>
public sealed class BilevelAveragerFuzzTests
{
    /// <summary>Full blocks, partial bottom and right edges and row padding all produce the same gray as counting source bits.</summary>
    [Test]
    public void ReducedPixelsAverageTheirSourceRectangle() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (a, b, seed) =>
    {
        const int maxSide = 40;
        const int bits = 8;
        var width = 1 + (a % maxSide);
        var height = 1 + (b % maxSide);
        var stride = ((width + bits - 1) / bits) + 1;
        var data = new byte[stride * height];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(seed + (a * i) + (i / stride));
        }

        for (var level = 0; level <= sizeof(uint); level++)
        {
            var side = 1 << level;
            var columns = (width + side - 1) / side;
            var count = columns * ((height + side - 1) / side);
            var sums = new int[count];
            var sizes = new int[count];
            var reduced = new byte[count];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var block = (x / side) + ((y / side) * columns);
                    sums[block] += (data[(y * stride) + (x / bits)] >> (bits - 1 - (x % bits))) & 1;
                    sizes[block]++;
                }
            }

            BilevelAverager.Average(data, width, height, stride, level, reduced);
            for (var i = 0; i < count; i++)
            {
                if (reduced[i] != sums[i] * byte.MaxValue / sizes[i])
                {
                    return false;
                }
            }
        }

        return true;
    });
}
