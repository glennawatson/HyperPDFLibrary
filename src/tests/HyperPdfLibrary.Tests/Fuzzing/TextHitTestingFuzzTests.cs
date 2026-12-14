// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares indexed hit testing with a two-pass search over the same characters.</summary>
public sealed class TextHitTestingFuzzTests
{
    /// <summary>The number of characters in a full hit-test block.</summary>
    private const int BlockSize = 32;

    /// <summary>A page large enough to be indexed.</summary>
    private const int IndexedSize = BlockSize * 4;

    /// <summary>Hits, ties, empty space and points outside the page agree with the direct search.</summary>
    [Test]
    public void BlocksMatchOriginalSearch() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (offset, row, reverse) =>
    {
        var chars = new PdfTextChar[IndexedSize + 1];
        for (var i = 0; i < chars.Length; i++)
        {
            var x = i % BlockSize;
            var y = (i / BlockSize) * BlockSize;
            var box = reverse ? new PdfRectangle(x + 1, y + 1, x, y) : new(x, y, x + 1, y + 1);
            chars[i] = default(PdfTextChar) with { Box = box, Kind = x == 0 ? PdfTextCharKind.Generated : PdfTextCharKind.Normal };
        }

        var point = new Vector2(offset % BlockSize, row % IndexedSize);
        var tolerance = row % BlockSize;
        var blocks = TextHitTesting.BuildBlocks(chars);
        var exact = new Vector2(1 + (offset % (BlockSize - 1)), BlockSize);
        foreach (var query in new[] { point, -point, exact, new(float.NaN, 0), new(0, float.PositiveInfinity), new(BlockSize + 1, 0), new(0, IndexedSize + BlockSize) })
        {
            foreach (var reach in new[] { Vector2.Zero, new Vector2(tolerance, 0), new(0, tolerance), new(tolerance) })
            {
                var expected = TextHitTestingRandomTests.Original(chars, query, reach.X, reach.Y);
                if (TextHitTesting.Find(chars, blocks, query, reach.X, reach.Y) != expected
                    || TextHitTesting.Find(chars, [], query, reach.X, reach.Y) != expected)
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>A nonfinite edge prevents a block's bounds from rejecting any point.</summary>
    [Test]
    public void NonfiniteEdgesMakeBlockUnbounded() => Gen.Byte.Sample(static index =>
    {
        foreach (var box in new PdfRectangle[] { new(float.NaN, 0, 1, 1), new(0, float.NaN, 1, 1), new(0, 0, float.NaN, 1), new(0, 0, 1, float.NaN) })
        {
            var chars = new PdfTextChar[IndexedSize];
            var position = index % IndexedSize;
            chars[position] = default(PdfTextChar) with { Box = box };
            var bounds = TextHitTesting.BuildBlocks(chars)[position / BlockSize].Bounds;
            if (bounds != new PdfRectangle(float.NegativeInfinity, float.NegativeInfinity, float.PositiveInfinity, float.PositiveInfinity))
            {
                return false;
            }
        }

        return true;
    });
}
