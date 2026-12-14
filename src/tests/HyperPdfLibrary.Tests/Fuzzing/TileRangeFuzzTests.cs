// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks direct tiling limits before any position is converted to an integer.</summary>
public sealed class TileRangeFuzzTests
{
    /// <summary>Translation by a whole number of pattern periods changes lattice coordinates by exactly that number.</summary>
    [Test]
    public void WholePeriodsTranslateTheRange() => Gen.Select(Gen.SByte, Gen.Byte).Sample(static (origin, seed) =>
    {
        var side = seed + 1;
        var unit = new SKRect(0, 0, side, side);
        var first = origin * side;
        var range = TileRange.Create(new(first, -first, first + side, -first + side), unit);
        return range == new TileRange(origin, origin + 1, -origin, -origin + 1);
    });

    /// <summary>Unrepresentable, reversed and over-budget ranges are not direct-draw candidates.</summary>
    [Test]
    public void DirectDrawingCannotExceedItsBudget() => Gen.Byte.Sample(static seed =>
    {
        var tile = new SKRect(0, 0, 1, 1);
        return TileRange.Create(new(0, seed, TileRange.MaxCopies - 1, seed), tile) is not null
            && TileRange.Create(new(0, seed, TileRange.MaxCopies, seed), tile) is null
            && TileRange.Create(new(-float.MaxValue, 0, seed, 1), tile) is null
            && TileRange.Create(new(0, 0, float.PositiveInfinity, seed), tile) is null
            && TileRange.Create(new(0, float.NaN, seed, 1), tile) is null
            && TileRange.Create(new(seed + 1, 0, seed, 1), tile) is null
            && TileRange.Create(new(0, seed + 1, 1, seed), tile) is null;
    });
}
