// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Tests.Filters;

namespace HyperPdfLibrary.Tests.Graphics;

/// <summary>Checks that averaging 1-bit rows into grey matches counting the white pixels of each block one by one.</summary>
public sealed class BilevelAveragerTests
{
    /// <summary>The seed of the random rows.</summary>
    private const uint Seed = 0x2545F491;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The white sample value.</summary>
    private const int White = 255;

    /// <summary>
    /// Verifies every block shape: whole blocks inside one byte, whole 16-pixel blocks over two bytes, and blocks that the
    /// image's right or bottom edge cuts short.
    /// </summary>
    /// <param name="width">The source width.</param>
    /// <param name="height">The source height.</param>
    /// <param name="levels">The halvings.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(37, 21, 1)]
    [Arguments(37, 21, 2)]
    [Arguments(37, 21, 3)]
    [Arguments(37, 21, 4)]
    [Arguments(64, 32, 4)]
    [Arguments(37, 21, 5)]
    public async Task AverageMatchesCountingEachPixel(int width, int height, int levels)
    {
        var rowBytes = (width + ByteBits - 1) / ByteBits;
        var rows = new SampleRandom(Seed).NextBytes(rowBytes * height);
        var side = 1 << levels;
        var samples = new byte[((width + side - 1) / side) * ((height + side - 1) / side)];

        BilevelAverager.Average(rows, width, height, rowBytes, levels, samples);

        await Assert.That(samples).IsEquivalentTo(Expected(rows, width, height, rowBytes, side));
    }

    /// <summary>Averages each block by testing its pixels one at a time.</summary>
    /// <param name="rows">The packed rows.</param>
    /// <param name="width">The source width.</param>
    /// <param name="height">The source height.</param>
    /// <param name="rowBytes">The packed row length.</param>
    /// <param name="side">The block side.</param>
    /// <returns>The grey samples.</returns>
    private static byte[] Expected(byte[] rows, int width, int height, int rowBytes, int side)
    {
        var reducedWidth = (width + side - 1) / side;
        var reducedHeight = (height + side - 1) / side;
        var expected = new byte[reducedWidth * reducedHeight];
        for (var by = 0; by < reducedHeight; by++)
        {
            for (var bx = 0; bx < reducedWidth; bx++)
            {
                var white = 0;
                var pixels = 0;
                for (var y = by * side; y < Math.Min((by + 1) * side, height); y++)
                {
                    for (var x = bx * side; x < Math.Min((bx + 1) * side, width); x++)
                    {
                        white += (rows[(y * rowBytes) + (x / ByteBits)] >> (ByteBits - 1 - (x % ByteBits))) & 1;
                        pixels++;
                    }
                }

                expected[(by * reducedWidth) + bx] = (byte)(white * White / pixels);
            }
        }

        return expected;
    }
}
