// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the JPEG 2000 coding chosen for images of any size and quality.</summary>
public sealed class Jpeg2000SettingsFuzzTests
{
    /// <summary>The longest side tried, past the largest that stays one tile.</summary>
    private const int LongestSide = 5000;

    /// <summary>The largest side that stays one tile.</summary>
    private const int SingleTileSide = 3072;

    /// <summary>The tile side of a larger image.</summary>
    private const int LargeTileSide = 2048;

    /// <summary>The most decomposition levels.</summary>
    private const int MostLevels = 5;

    /// <summary>The highest quality.</summary>
    private const int BestQuality = 100;

    /// <summary>The lowest quality tried, below the lowest the coder takes.</summary>
    private const int LowestQuality = -5;

    /// <summary>The highest quality tried, above the highest the coder takes.</summary>
    private const int HighestQuality = 200;

    /// <summary>Small sides and sides about the tile limit.</summary>
    private static readonly Gen<int> Side = Gen.OneOf(Gen.Int[1, 16], Gen.Int[SingleTileSide - 1, SingleTileSide + 1], Gen.Int[1, LongestSide]);

    /// <summary>Qualities, often the highest.</summary>
    private static readonly Gen<int> Quality = Gen.OneOf(Gen.Const(BestQuality), Gen.Int[LowestQuality, HighestQuality]);

    /// <summary>Tiles keep an image up to the limit whole and cut a larger one, and only a lossy file is quantized.</summary>
    [Test]
    public void TilesAndStepFollowTheImage() =>
        Gen.Select(Side, Side, Gen.Bool, Quality).Sample(static (width, height, lossy, quality) =>
        {
            var options = Jpeg2000Settings.For(new(width, height), lossy, quality);
            return options.TileSize.Width == (width <= SingleTileSide ? width : LargeTileSide)
                && options.TileSize.Height == (height <= SingleTileSide ? height : LargeTileSide)
                && options.DecompositionLevels is >= 0 and <= MostLevels
                && (lossy ? options.QuantizationStep >= 1F : options.QuantizationStep == 0F);
        });
}
