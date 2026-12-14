// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks coverage and clip composition against rectangles and reflected polygons.</summary>
public sealed class CoverageBufferFuzzTests
{
    /// <summary>A partially covered second winding subtracts coverage with even-odd fill but leaves nonzero fill solid.</summary>
    [Test]
    public void SecondWindingFoldsBack() => Gen.Byte.Sample(static seed =>
    {
        var overlap = (byte)(1 + (seed % (byte.MaxValue - 1)));
        var fraction = overlap / (float)byte.MaxValue;
        using var edges = new EdgeList();
        using var shape = new CoverageBuffer();
        foreach (var right in new[] { 1F, fraction })
        {
            edges.Add(0, 0, 0, 1);
            edges.Add(right, 1, right, 0);
        }

        shape.Begin(0, 0, 1, 1);
        shape.Add(edges);
        Span<byte> pixel = stackalloc byte[1];
        _ = shape.ReadRow(0, true, pixel);
        if (pixel[0] != byte.MaxValue - overlap)
        {
            return false;
        }

        shape.Begin(0, 0, 1, 1);
        shape.Add(edges);
        _ = shape.ReadRow(0, false, pixel);
        return pixel[0] == byte.MaxValue;
    });

    /// <summary>Clip masks intersect, return to their previous contents on restore and discard pooled data on a resize.</summary>
    [Test]
    public void NestedClipRestoresMaskAndBounds() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, evenOdd) =>
    {
        var width = seed + 1 + 1 + 1;
        const int height = 3;
        using var edges = new EdgeList();
        using var shape = new CoverageBuffer();
        using var clip = new ClipStack();
        var scratch = new byte[width];
        clip.Reset(width, height);
        clip.Restore();
        clip.Save();
        clip.IntersectRect(new(0, 0, width, height));
        FillRectangle(shape, edges, width, height, 1, width - 1);
        clip.IntersectShape(shape, evenOdd, scratch);
        if (!clip.HasMask || clip.MaskRow(0, 0, width).ContainsAnyExcept((byte)0) || clip.MaskRow(1, 1, 1)[0] != byte.MaxValue)
        {
            return false;
        }

        clip.Save();
        FillRectangle(shape, edges, width, height, 0, width);
        clip.IntersectShape(shape, !evenOdd, scratch);
        var first = clip.MaskRow(0, 0, width);
        var middle = clip.MaskRow(1, 0, width);
        if (first.ContainsAnyExcept((byte)0) || middle[0] != 0 || middle[^1] != 0 || middle[1..^1].ContainsAnyExcept(byte.MaxValue))
        {
            return false;
        }

        clip.Restore();
        if (clip.MaskRow(1, 1, width - 1 - 1).ContainsAnyExcept(byte.MaxValue))
        {
            return false;
        }

        clip.Restore();
        FillRectangle(shape, edges, width, height, 0, width);
        clip.IntersectShape(shape, true, scratch);
        clip.Reset(width, height);
        clip.Reset(width, height + 1);
        return !clip.HasMask && clip.Bounds == new PixelRect(0, 0, width, height + 1);
    });

    /// <summary>Mirroring the direction of every polygon edge changes winding sign but not coverage.</summary>
    [Test]
    public void ReversingPolygonPreservesCoverage() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (a, b, odd) =>
    {
        const int side = 16;
        const float scale = 8;
        var x = (a - (byte.MaxValue / 0x02)) / scale;
        var y = (b - (byte.MaxValue / 0x02)) / scale;
        using var forward = new EdgeList { KeepsLevelEdges = true };
        using var reverse = new EdgeList { KeepsLevelEdges = true };
        forward.Add(-1, y, x, side + 1);
        forward.Add(x, side + 1, side + 1, -1);
        forward.Add(side + 1, -1, -1, y);
        reverse.Add(-1, y, side + 1, -1);
        reverse.Add(side + 1, -1, x, side + 1);
        reverse.Add(x, side + 1, -1, y);
        using var left = new CoverageBuffer();
        using var right = new CoverageBuffer();
        left.Begin(0, 0, side, side);
        right.Begin(0, 0, side, side);
        left.Add(forward);
        right.Add(reverse);
        for (var row = 0; row < side; row++)
        {
            var l = new byte[side];
            var r = new byte[side];
            _ = left.ReadRow(row, odd, l);
            _ = right.ReadRow(row, odd, r);
            for (var column = 0; column < side; column++)
            {
                if (Math.Abs(l[column] - r[column]) > 1)
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Prepares coverage for a rectangle spanning the middle rows of a surface.</summary>
    /// <param name="shape">The reusable coverage buffer.</param>
    /// <param name="edges">The reusable edge list.</param>
    /// <param name="width">The surface width.</param>
    /// <param name="height">The surface height.</param>
    /// <param name="left">The first column.</param>
    /// <param name="right">One past the last column.</param>
    internal static void FillRectangle(CoverageBuffer shape, EdgeList edges, int width, int height, int left, int right)
    {
        edges.Clear();
        edges.Add(left, 1, left, height - 1);
        edges.Add(left, height - 1, right, height - 1);
        edges.Add(right, height - 1, right, 1);
        edges.Add(right, 1, left, 1);
        shape.Begin(0, 0, width, height);
        shape.Add(edges);
    }
}
