// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks cap geometry, dash phase and closed subpath joins against the stroked edges.</summary>
public sealed class StrokerFuzzTests
{
    /// <summary>An empty-length dash pattern leaves a stroke solid.</summary>
    private static readonly float[] ZeroPattern = [0, 0];

    /// <summary>Alternating one-unit dashes and gaps.</summary>
    private static readonly float[] UnitPattern = [1, 1];

    /// <summary>A long dashed segment stops after its cut budget, without coalescing the unprocessed tail into a solid stroke.</summary>
    [Test]
    public void LongDashPatternEndsAtBudget() => Gen.Byte.Sample(
        static offset =>
        {
            const int cuts = 100_000;
            const int length = 131_072;
            var builder = new PdfPathBuilder();
            builder.MoveTo(offset, 0);
            builder.LineTo(offset + length, 0);
            using var stroker = new Stroker();
            using var edges = new EdgeList { KeepsLevelEdges = true };
            stroker.Stroke(builder.Detach(), Matrix3x2.Identity, new(sizeof(ushort), 0, 0, 1, UnitPattern, 0), edges);
            return FuzzInputs.Near(edges.Left, offset) && FuzzInputs.Near(edges.Right, offset + cuts - 1);
        },
        iter: sizeof(uint));

    /// <summary>A move alone paints nothing. Coincident endpoints or a closed point paint only for round caps.</summary>
    [Test]
    public void DegenerateSubpathsNeedRoundCaps() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (x, y) =>
    {
        var builder = new PdfPathBuilder();
        using var stroker = new Stroker();
        using var edges = new EdgeList { KeepsLevelEdges = true };
        for (var cap = 0; cap <= sizeof(ushort); cap++)
        {
            for (var kind = 0; kind <= sizeof(ushort); kind++)
            {
                builder.MoveTo(x, y);
                if (kind == 1)
                {
                    builder.LineTo(x, y);
                }
                else if (kind == sizeof(ushort))
                {
                    builder.Close();
                }

                edges.Clear();
                stroker.Stroke(builder.Detach(), Matrix3x2.Identity, new(sizeof(uint), cap, 0, 1, default, 0), edges);
                if ((edges.Count != 0) != (cap == 1 && kind != 0))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Adding complete dash periods to a phase preserves the outline, including odd patterns that alternate on each repeat.</summary>
    [Test]
    public void AddingWholeDashPeriodsPreservesEdges() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, closed, odd) =>
    {
        var builder = new PdfPathBuilder();
        builder.LineTo(0, 0);
        builder.MoveTo(0, 0);
        builder.LineTo(1, 0);
        builder.LineTo(sizeof(uint), 0);
        builder.LineTo(sizeof(uint), 0);
        builder.LineTo(1, sizeof(uint));
        builder.LineTo(sizeof(uint), 0);
        builder.QuadTo(0, 1, 1, 0);
        builder.CubicTo(0, 1, 1, 0, sizeof(uint), sizeof(uint));
        if (closed)
        {
            builder.Close();
            builder.LineTo(1, -1);
        }

        var path = builder.Detach();
        using var stroker = new Stroker();
        using var left = new EdgeList { KeepsLevelEdges = true };
        using var right = new EdgeList { KeepsLevelEdges = true };
        float[] pattern = odd ? [0, 1, sizeof(ushort)] : [sizeof(ushort), 1];
        var period = odd ? 0x06 : 0x03;
        var phase = seed % period;
        for (var cap = 0; cap <= sizeof(ushort); cap++)
        {
            for (var join = 0; join <= sizeof(ushort); join++)
            {
                left.Clear();
                right.Clear();
                var style = new StrokeStyle(sizeof(ushort), cap, join, seed, pattern, phase);
                stroker.Stroke(path, Matrix3x2.Identity, style, left);
                stroker.Stroke(path, Matrix3x2.Identity, style with { DashPhase = phase + period }, right);
                if (left.Count == 0 || !left.Values.SequenceEqual(right.Values))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>An open horizontal solid line has the requested width and projects half a width at non-butt ends.</summary>
    [Test]
    public void HorizontalLineHasExpectedCapExtent() => Gen.Byte.Sample(static seed =>
    {
        var length = seed + 1;
        var builder = new PdfPathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(length, 0);
        var line = builder.Detach();
        using var stroker = new Stroker();
        using var edges = new EdgeList { KeepsLevelEdges = true };
        for (var cap = 0; cap <= sizeof(ushort); cap++)
        {
            edges.Clear();
            var style = new StrokeStyle(sizeof(ushort), cap, 0, 1, ZeroPattern, float.NaN);
            stroker.Stroke(line, default, style, edges);
            if (edges.Count != 0)
            {
                return false;
            }

            stroker.Stroke(line, Matrix3x2.Identity, style, edges);
            var endsMatch = cap == 0 ? edges.Left is 0 && FuzzInputs.Near(edges.Right, length) : edges.Left < 0 && edges.Right > length;
            if (!FuzzInputs.Near(edges.Top, -1) || !FuzzInputs.Near(edges.Bottom, 1) || !endsMatch)
            {
                return false;
            }
        }

        return true;
    });
}
