// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Tests.Filters;

namespace HyperPdfLibrary.Tests.Graphics;

/// <summary>Tests how <see cref="ImageAlpha.ResamplePlane"/> resizes soft mask planes through HyperCodecs.</summary>
public sealed class ImageAlphaTests
{
    /// <summary>The seed of the random planes.</summary>
    private const uint Seed = 987_654;

    /// <summary>Half of a block's pixel count, which rounds its average to the nearest level.</summary>
    private const int Half = 2;

    /// <summary>The level of the constant planes.</summary>
    private const byte Constant = 0x5A;

    /// <summary>The source and target sizes tried: source width, source height, target width, target height.</summary>
    private static readonly int[][] Sizes =
    [
        [1, 1, 1, 1], [1, 1, 5, 3], [7, 5, 3, 2], [8, 8, 8, 8], [9, 4, 2, 7], [33, 21, 5, 4], [100, 64, 37, 41], [64, 100, 130, 77], [1_000, 3, 1, 1], [3, 1_000, 2, 999],
    ];

    /// <summary>The source sizes and whole-number factors tried for exact box averages: width, height, factor.</summary>
    private static readonly int[][] BoxSizes = [[8, 8, 2], [12, 9, 3], [64, 32, 4], [30, 20, 5]];

    /// <summary>Verifies that shrinking by a whole-number factor gives each block's rounded average.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WholeFactorShrinkAveragesEachBlock()
    {
        var random = new SampleRandom(Seed);
        foreach (var size in BoxSizes)
        {
            var (sourceWidth, sourceHeight, factor) = (size[0], size[1], size[^1]);
            var source = random.NextBytes(sourceWidth * sourceHeight);
            var width = sourceWidth / factor;
            var height = sourceHeight / factor;
            var actual = new byte[width * height];
            ImageAlpha.ResamplePlane(source, sourceWidth, sourceHeight, actual, width, height, CancellationToken.None);

            await Assert.That(actual).IsEquivalentTo(BlockAverages(source, sourceWidth, factor, width, height)).Because($"{sourceWidth}x{sourceHeight} by {factor}");
        }
    }

    /// <summary>Verifies that a constant plane stays the same level at every size, growing, shrinking or both.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConstantPlaneStaysConstant()
    {
        foreach (var size in Sizes)
        {
            var source = new byte[size[0] * size[1]];
            source.AsSpan().Fill(Constant);
            var actual = new byte[size[2] * size[^1]];
            ImageAlpha.ResamplePlane(source, size[0], size[1], actual, size[2], size[^1], CancellationToken.None);

            await Assert.That(Array.TrueForAll(actual, static level => level == Constant)).IsTrue().Because($"{size[0]}x{size[1]} to {size[2]}x{size[^1]}");
        }
    }

    /// <summary>Verifies that resampled levels stay between the darkest and lightest source levels, and that one size copies.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ResampledLevelsStayWithinTheSource()
    {
        var random = new SampleRandom(Seed);
        foreach (var size in Sizes)
        {
            var source = random.NextBytes(size[0] * size[1]);
            var actual = new byte[size[2] * size[^1]];
            ImageAlpha.ResamplePlane(source, size[0], size[1], actual, size[2], size[^1], CancellationToken.None);

            await Assert.That(actual.Min()).IsGreaterThanOrEqualTo(source.Min());
            await Assert.That(actual.Max()).IsLessThanOrEqualTo(source.Max());
            if (size[0] == size[2] && size[1] == size[^1])
            {
                await Assert.That(actual).IsEquivalentTo(source);
            }
        }
    }

    /// <summary>Averages each block of a plane, rounding half up.</summary>
    /// <param name="source">The plane.</param>
    /// <param name="sourceWidth">The plane width.</param>
    /// <param name="factor">The block side.</param>
    /// <param name="width">The blocks across.</param>
    /// <param name="height">The blocks down.</param>
    /// <returns>The averages.</returns>
    private static byte[] BlockAverages(byte[] source, int sourceWidth, int factor, int width, int height)
    {
        var target = new byte[width * height];
        var count = factor * factor;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var sum = 0;
                for (var row = y * factor; row < (y + 1) * factor; row++)
                {
                    for (var column = x * factor; column < (x + 1) * factor; column++)
                    {
                        sum += source[(row * sourceWidth) + column];
                    }
                }

                target[(y * width) + x] = (byte)((sum + (count / Half)) / count);
            }
        }

        return target;
    }
}
