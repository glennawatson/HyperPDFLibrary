// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>
/// Encodes the top left square of a scanned page as JP2 with the settings the PDF writer and optimiser choose: lossless,
/// lossy at quality 80, and lossless in tiles and quality layers. The page is decoded from the 5/3 fixture the decoder
/// benchmarks use.
/// </summary>
public class HyperPdfJpxEncodeBenchmarks
{
    /// <summary>The side of the square encoded.</summary>
    private const int Side = 1024;

    /// <summary>The tile side of the tiled options.</summary>
    private const int TileSide = 512;

    /// <summary>The quality layers of the layered options.</summary>
    private const ushort Layers = 3;

    /// <summary>The quality of the lossy options.</summary>
    private const int Quality = 80;

    /// <summary>The size of the square.</summary>
    private static readonly ImageSize Size = new(Side, Side);

    /// <summary>The output, reused between runs as the optimiser reuses its buffer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The square to encode, RGB.</summary>
    private byte[] _samples = [];

    /// <summary>Options for a lossless file.</summary>
    private Jpeg2000EncodingOptions _lossless;

    /// <summary>Options for a lossy file.</summary>
    private Jpeg2000EncodingOptions _lossy;

    /// <summary>Options for a lossless file in tiles and layers.</summary>
    private Jpeg2000EncodingOptions _tiled;

    /// <summary>Decodes the page and cuts out the square.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var data = Convert.FromBase64String(HyperPdfJpxPages.Reversible);
        var header = HyperPdfJpxPages.HeaderOf(data);
        var page = HyperPdfJpxPages.RgbSamples(data, new(header.Width, header.Height));
        const int rowBytes = Side * HyperPdfJpxPages.Rgb;
        _samples = new byte[rowBytes * Side];
        for (var y = 0; y < Side; y++)
        {
            page.AsSpan(y * header.Width * HyperPdfJpxPages.Rgb, rowBytes).CopyTo(_samples.AsSpan(y * rowBytes));
        }

        _lossless = Jpeg2000Settings.For(Size, false, Quality);
        _lossy = Jpeg2000Settings.For(Size, true, Quality);
        _tiled = _lossless with { TileSize = new(TileSide, TileSide), QualityLayers = Layers };
    }

    /// <summary>Encodes losslessly.</summary>
    /// <returns>The file length.</returns>
    [Benchmark(Baseline = true)]
    public int Lossless() => Encode(in _lossless);

    /// <summary>Encodes lossily at quality 80.</summary>
    /// <returns>The file length.</returns>
    [Benchmark]
    public int Lossy() => Encode(in _lossy);

    /// <summary>Encodes losslessly in four tiles and three layers.</summary>
    /// <returns>The file length.</returns>
    [Benchmark]
    public int LosslessTiledLayered() => Encode(in _tiled);

    /// <summary>Encodes the square into the reused output.</summary>
    /// <param name="options">The coding options.</param>
    /// <returns>The file length.</returns>
    private int Encode(in Jpeg2000EncodingOptions options)
    {
        _output.ResetWrittenCount();
        Jpeg2000Settings.EncodeJp2(_samples, Size, HyperPdfJpxPages.Rgb, options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
