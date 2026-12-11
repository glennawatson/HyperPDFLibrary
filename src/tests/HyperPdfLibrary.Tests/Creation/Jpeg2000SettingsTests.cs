// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Tests the JPEG 2000 coding the PDF writer and optimiser choose for an image.</summary>
public sealed class Jpeg2000SettingsTests
{
    /// <summary>The largest side kept in one tile.</summary>
    private const int SingleTileSide = 3072;

    /// <summary>The tile side of larger images.</summary>
    private const int LargeTileSide = 2048;

    /// <summary>The most decomposition levels chosen.</summary>
    private const int MaxLevels = 5;

    /// <summary>A middling quality.</summary>
    private const int Quality = 75;

    /// <summary>The side of the encoded test image.</summary>
    private const int Side = 24;

    /// <summary>The highest quality, which uses the finest step.</summary>
    private const int HighestQuality = 100;

    /// <summary>How many times wider than tall the levels cases are, so the height is the smaller side.</summary>
    private const int WiderBy = 2;

    /// <summary>Verifies that a lossless choice has no quantization and a lossy one does, finer at higher quality.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LossyStepShrinksAsQualityRises()
    {
        var size = new ImageSize(Side, Side);

        await Assert.That(Jpeg2000Settings.For(size, false, Quality).QuantizationStep).IsEqualTo(0F);
        await Assert.That(Jpeg2000Settings.For(size, true, Quality).QuantizationStep).IsGreaterThan(Jpeg2000Settings.For(size, true, Quality + 1).QuantizationStep);
        await Assert.That(Jpeg2000Settings.For(size, true, HighestQuality).QuantizationStep).IsEqualTo(1F);
        await Assert.That(Jpeg2000Settings.For(size, true, 0).QuantizationStep).IsEqualTo(Jpeg2000Settings.For(size, true, 1).QuantizationStep);
    }

    /// <summary>Verifies that images up to 3072 a side stay in one tile and larger ones use 2048 tiles.</summary>
    /// <param name="side">The image side.</param>
    /// <param name="expectedTile">The tile side.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(100, 100)]
    [Arguments(SingleTileSide, SingleTileSide)]
    [Arguments(SingleTileSide + 1, LargeTileSide)]
    public async Task TileSizeFollowsTheImageSide(int side, int expectedTile)
    {
        var options = Jpeg2000Settings.For(new(side, side), false, Quality);

        await Assert.That(options.TileSize).IsEqualTo(new(expectedTile, expectedTile));
    }

    /// <summary>Verifies that the levels leave the lowest band a few samples, never below zero or above five.</summary>
    /// <param name="side">The smaller image side.</param>
    /// <param name="expectedLevels">The levels chosen.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 0)]
    [Arguments(4, 0)]
    [Arguments(16, 2)]
    [Arguments(64, 4)]
    [Arguments(5000, MaxLevels)]
    public async Task LevelsFollowTheSmallerSide(int side, int expectedLevels)
    {
        var options = Jpeg2000Settings.For(new(side * WiderBy, side), false, Quality);

        await Assert.That(options.DecompositionLevels).IsEqualTo(expectedLevels);
    }

    /// <summary>Verifies that grey and RGB files decode back to the samples given, so the colour transform is used only where it applies.</summary>
    /// <param name="components">1 for grey or 3 for RGB.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task LosslessFilesDecodeToTheirSamples(int components, CancellationToken cancellationToken)
    {
        var size = new ImageSize(Side, Side);
        var samples = CodecTestImages.Gradient(size, components);
        var file = new ArrayBufferWriter<byte>();

        Jpeg2000Settings.EncodeJp2(samples, size, components, Jpeg2000Settings.For(size, false, Quality), file, cancellationToken);
        var planes = Jpeg2000Planes.Decode(file.WrittenSpan.ToArray(), cancellationToken);

        await Assert.That(planes.Length).IsEqualTo(components);
        for (var c = 0; c < components; c++)
        {
            var expected = Enumerable.Range(0, Side * Side).Select(i => (int)samples[(i * components) + c]).ToArray();
            await Assert.That(planes[c]).IsEquivalentTo(expected);
        }
    }
}
