// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Graphics.Images.Jpeg;

namespace HyperPdfLibrary.Tests.Graphics.Jpeg;

/// <summary>Tests for the managed JPEG decoder and the header rules.</summary>
public sealed class JpegDecoderTests
{
    /// <summary>The largest difference from the reference when chroma is not subsampled.</summary>
    private const int FullChromaTolerance = 3;

    /// <summary>The largest difference when the reference smooths chroma and the managed decoder repeats it.</summary>
    private const int SubsampledTolerance = 14;

    /// <summary>The components of the RGB images.</summary>
    private const int RgbComponents = 3;

    /// <summary>The components of the CMYK images.</summary>
    private const int CmykComponents = 4;

    /// <summary>The blocks across the hand-built images.</summary>
    private const int BlocksAcross = 4;

    /// <summary>The blocks down the hand-built images.</summary>
    private const int BlocksDown = 2;

    /// <summary>The restart interval of the restart test, in blocks.</summary>
    private const int RestartInterval = 3;

    /// <summary>The value a gradient channel is held at.</summary>
    private const byte FlatChannel = 128;

    /// <summary>The number of bytes of the progressive CMYK file kept by the truncation test.</summary>
    private const int TruncatedLength = 760;

    /// <summary>The Adobe transform of a YCCK file.</summary>
    private const int YcckTransform = 2;

    /// <summary>The black value of the YCCK test.</summary>
    private const byte Black = 10;

    /// <summary>The CMY value that YCbCr (128, 128, 128) converts to: 255 minus 128.</summary>
    private const byte InvertedGray = 127;

    /// <summary>The Cr value that saturates red.</summary>
    private const byte HighChroma = 255;

    /// <summary>The multiplier that spreads the hand-built values.</summary>
    private const int ValueStride = 29;

    /// <summary>The offset that spreads the hand-built values by component.</summary>
    private const int ComponentStride = 53;

    /// <summary>The offset of the hand-built values.</summary>
    private const int ValueOffset = 7;

    /// <summary>The Adobe transform byte for no conversion.</summary>
    private const int AdobeNone = 0;

    /// <summary>The sample precision written in headers.</summary>
    private const int Precision = 8;

    /// <summary>The CMYK pixel the gray YCCK test expects.</summary>
    private static readonly byte[] ExpectedGray = [InvertedGray, InvertedGray, InvertedGray, Black];

    /// <summary>Decodes grey, RGB and progressive JPEG samples against independently decoded pixels.</summary>
    /// <param name="name">The fixture name.</param>
    /// <param name="convert">Whether the JPEG uses luma and chroma samples.</param>
    /// <param name="tolerance">The allowed channel difference.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("gray", false, FullChromaTolerance)]
    [Arguments("rgb444", true, FullChromaTolerance)]
    [Arguments("rgb420", true, SubsampledTolerance)]
    [Arguments("progressive", true, SubsampledTolerance)]
    public async Task DecodedPixelsMatchReference(string name, bool convert, int tolerance, CancellationToken cancellationToken)
    {
        var jpeg = await ReferenceJpegFiles.ReadAsync($"{name}.jpg", cancellationToken);
        var reference = await ReferenceJpegFiles.ReadAsync($"{name}.pixels", cancellationToken);
        var output = new byte[reference.Length];

        await Assert.That(JpegDecoder.TryDecode(jpeg, convert, output, cancellationToken)).IsTrue();
        var largest = 0;
        for (var i = 0; i < output.Length; i++)
        {
            largest = Math.Max(largest, Math.Abs(output[i] - reference[i]));
        }

        await Assert.That(largest).IsLessThanOrEqualTo(tolerance);
    }

    /// <summary>Without conversion the samples are the stored values, with or without restart markers.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RawSamplesSurviveRestartIntervals()
    {
        var values = BlockValues(CmykComponents);
        var plain = JpegTestEncoder.Encode(new(BlocksAcross, BlocksDown, CmykComponents, AdobeNone, 0), values);
        var restarts = JpegTestEncoder.Encode(new(BlocksAcross, BlocksDown, CmykComponents, AdobeNone, RestartInterval), values);
        var first = new byte[BlocksAcross * BlocksDown * JpegTestEncoder.BlockSide * JpegTestEncoder.BlockSide * CmykComponents];
        var second = new byte[first.Length];

        await Assert.That(JpegDecoder.TryDecode(plain, false, first)).IsTrue();
        await Assert.That(JpegDecoder.TryDecode(restarts, false, second)).IsTrue();
        await Assert.That(second).IsEquivalentTo(first);
        await Assert.That(Matches(first, values, CmykComponents)).IsTrue();
    }

    /// <summary>YCCK samples convert to CMYK with K unchanged.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task YcckConvertsToCmyk()
    {
        var gray = JpegTestEncoder.Encode(new(1, 1, CmykComponents, YcckTransform, 0), [FlatChannel, FlatChannel, FlatChannel, Black]);
        var bright = JpegTestEncoder.Encode(new(1, 1, CmykComponents, YcckTransform, 0), [FlatChannel, FlatChannel, HighChroma, Black]);
        var output = new byte[JpegTestEncoder.BlockSide * JpegTestEncoder.BlockSide * CmykComponents];

        await Assert.That(JpegDecoder.TryDecode(gray, true, output)).IsTrue();
        await Assert.That(output.AsSpan(0, CmykComponents).ToArray()).IsEquivalentTo(ExpectedGray);
        await Assert.That(JpegDecoder.TryDecode(bright, true, output)).IsTrue();
        await Assert.That(output[0]).IsEqualTo((byte)0);
    }

    /// <summary>A truncated progressive JPEG keeps what was decoded.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TruncatedDataStillDecodes()
    {
        var jpeg = JpegFixtures.CmykProgressive.AsSpan(0, TruncatedLength).ToArray();
        var output = new byte[JpegFixtures.CmykProgressiveWidth * JpegFixtures.CmykProgressiveHeight * CmykComponents];

        await Assert.That(JpegDecoder.TryDecode(jpeg, false, output)).IsTrue();
    }

    /// <summary>Data that is not a JPEG fails.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GarbageFails()
    {
        var output = new byte[JpegTestEncoder.BlockSide];

        await Assert.That(JpegDecoder.TryDecode("not a jpeg"u8, false, output)).IsFalse();
        await Assert.That(JpegDecoder.TryDecode([], false, output)).IsFalse();
    }

    /// <summary>The header scan reads the size, process, component count and Adobe transform.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadersAreRead()
    {
        var found = JpegMarkers.TryReadInfo(JpegFixtures.CmykProgressive, out var cmyk);
        var rgbFound = JpegMarkers.TryReadInfo(JpegFixtures.ProgressiveRgb, out var rgb);

        await Assert.That(found).IsTrue();
        await Assert.That(cmyk.Components).IsEqualTo(CmykComponents);
        await Assert.That(cmyk.AdobeTransform).IsEqualTo(YcckTransform);
        await Assert.That(cmyk.Process).IsEqualTo(JpegProcess.Progressive);
        await Assert.That(cmyk.Width).IsEqualTo(JpegFixtures.CmykProgressiveWidth);
        await Assert.That(cmyk.Height).IsEqualTo(JpegFixtures.CmykProgressiveHeight);
        await Assert.That(rgbFound).IsTrue();
        await Assert.That(rgb.Components).IsEqualTo(RgbComponents);
        await Assert.That(rgb.HasAdobe).IsFalse();
    }

    /// <summary>Three-component files convert unless the Adobe marker says 0 or, without it, /ColorTransform is 0.</summary>
    /// <param name="adobe">The Adobe transform, or -1.</param>
    /// <param name="colorTransform">The /ColorTransform value, or -1.</param>
    /// <param name="expected">Whether YCbCr converts to RGB.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(-1, -1, true)]
    [Arguments(-1, 1, true)]
    [Arguments(-1, 0, false)]
    [Arguments(0, 1, false)]
    [Arguments(1, 0, true)]
    [Arguments(0, -1, false)]
    public async Task ThreeComponentRule(int adobe, int colorTransform, bool expected)
    {
        var info = new JpegInfo(1, 1, RgbComponents, Precision, JpegProcess.Sequential, adobe, false);

        await Assert.That(info.UsesColorTransform(colorTransform)).IsEqualTo(expected);
    }

    /// <summary>Three components labelled R, G and B are never converted unless Adobe says so.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RgbIdsAreNotConverted()
    {
        var info = new JpegInfo(1, 1, RgbComponents, Precision, JpegProcess.Sequential, -1, true);

        await Assert.That(info.UsesColorTransform(-1)).IsFalse();
    }

    /// <summary>Four-component files convert when the Adobe marker is not 0 or, without it, /ColorTransform is 1.</summary>
    /// <param name="adobe">The Adobe transform, or -1.</param>
    /// <param name="colorTransform">The /ColorTransform value, or -1.</param>
    /// <param name="expected">Whether YCCK converts to CMYK.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(-1, -1, false)]
    [Arguments(-1, 0, false)]
    [Arguments(-1, 1, true)]
    [Arguments(0, 1, false)]
    [Arguments(2, 0, true)]
    [Arguments(2, -1, true)]
    public async Task FourComponentRule(int adobe, int colorTransform, bool expected)
    {
        var info = new JpegInfo(1, 1, CmykComponents, Precision, JpegProcess.Sequential, adobe, false);

        await Assert.That(info.UsesColorTransform(colorTransform)).IsEqualTo(expected);
    }

    /// <summary>Makes the values of the hand-built blocks.</summary>
    /// <param name="components">The components per block.</param>
    /// <returns>One value per block and component.</returns>
    internal static byte[] BlockValues(int components)
    {
        var values = new byte[BlocksAcross * BlocksDown * components];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (byte)(((i * ValueStride) + ((i % components) * ComponentStride) + ValueOffset) % (byte.MaxValue + 1));
        }

        return values;
    }

    /// <summary>Checks that decoded samples equal the per-block values.</summary>
    /// <param name="samples">The decoded interleaved samples.</param>
    /// <param name="values">The block values.</param>
    /// <param name="components">The components per pixel.</param>
    /// <returns><see langword="true"/> when every sample matches.</returns>
    private static bool Matches(byte[] samples, byte[] values, int components)
    {
        const int width = BlocksAcross * JpegTestEncoder.BlockSide;
        for (var i = 0; i < samples.Length; i++)
        {
            var pixel = i / components;
            var block = (((pixel / width) / JpegTestEncoder.BlockSide) * BlocksAcross) + ((pixel % width) / JpegTestEncoder.BlockSide);
            if (samples[i] != values[(block * components) + (i % components)])
            {
                return false;
            }
        }

        return true;
    }
}
