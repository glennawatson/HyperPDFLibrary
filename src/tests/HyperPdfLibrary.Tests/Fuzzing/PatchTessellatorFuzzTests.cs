// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics.Shadings;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks planar Coons patches and bounded adaptive tessellation.</summary>
public sealed class PatchTessellatorFuzzTests
{
    /// <summary>The side of a cubic control grid.</summary>
    private const int Side = 4;

    /// <summary>An affine control grid reconstructed from its boundary must retain its four interior points.</summary>
    [Test]
    public void CoonsInteriorPreservesPlanes() => Gen.Select(Gen.SByte, Gen.SByte, Gen.SByte).Sample(static (a, b, shift) =>
    {
        var expected = new PdfPoint[Side * Side];
        for (var i = 0; i < Side; i++)
        {
            for (var j = 0; j < Side; j++)
            {
                expected[(i * Side) + j] = new((a * i) + (b * j) + shift, (b * i) - (a * j) - shift);
            }
        }

        var grid = expected.ToArray();
        foreach (var i in new[] { 0x05, 0x06, 0x09, 0x0A })
        {
            grid[i] = default;
        }

        PatchTessellator.FillCoonsInterior(grid);
        const int max = 32;
        const int target = 3;
        return grid.SequenceEqual(expected) && PatchTessellator.CellCount(-1, -1) == sizeof(ushort)
            && PatchTessellator.CellCount(0, a) == Math.Clamp((int)a, sizeof(ushort), max)
            && PatchTessellator.CellCount(MathF.Abs(b) * target, 0) == Math.Clamp(Math.Abs((int)b), sizeof(ushort), max)
            && PatchTessellator.CellCount(float.MaxValue, 0) == max && PatchTessellator.CellCount(float.NaN, 0) == max;
    });
}
