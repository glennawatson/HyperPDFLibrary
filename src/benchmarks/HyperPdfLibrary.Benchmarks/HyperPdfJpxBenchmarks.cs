// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>
/// Decodes full scanned pages through the PDF JPXDecode path to BGRA: a 5/3 lossless page, a 9/7 page, and the 5/3 page
/// re-encoded as HTJ2K (ITU-T Rec. T.814). The 5/3 page is also decoded to component planes by HyperCodecs alone, so the
/// time the PDF side adds (colour plan, row conversion, BGRA output) can be told apart from the codec's own time.
/// </summary>
public class HyperPdfJpxBenchmarks
{
    /// <summary>The decomposition levels of the HTJ2K page.</summary>
    private const int HtLevels = 5;

    /// <summary>The tile side of the HTJ2K page, large enough to hold the page in one tile.</summary>
    private const int HtTileSide = 4096;

    /// <summary>The scratch cache a document owns, shared by every decode as the image decoder shares it in a document.</summary>
    private readonly ScratchPools _scratch = new();

    /// <summary>The 5/3 page.</summary>
    private byte[] _reversible = [];

    /// <summary>The 5/3 page as HTJ2K.</summary>
    private byte[] _highThroughput = [];

    /// <summary>The 9/7 page.</summary>
    private byte[] _irreversible = [];

    /// <summary>The image header of the 5/3 page.</summary>
    private ImageHeader _reversibleHeader;

    /// <summary>The image header of the 9/7 page.</summary>
    private ImageHeader _irreversibleHeader;

    /// <summary>The planar sample buffer of the codec-only decode.</summary>
    private int[] _planes = [];

    /// <summary>Loads the pages, reads their sizes and re-encodes the 5/3 page as HTJ2K.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _reversible = Convert.FromBase64String(HyperPdfJpxPages.Reversible);
        _irreversible = Convert.FromBase64String(HyperPdfJpxPages.Irreversible);
        _reversibleHeader = HyperPdfJpxPages.HeaderOf(_reversible);
        _irreversibleHeader = HyperPdfJpxPages.HeaderOf(_irreversible);

        var size = new ImageSize(_reversibleHeader.Width, _reversibleHeader.Height);
        var samples = HyperPdfJpxPages.RgbSamples(_reversible, size);
        var layout = new Jpeg2000PackedLayout(size, HyperPdfJpxPages.Rgb, HyperPdfJpxPages.SampleBits);
        var options = Jpeg2000EncodingOptions.Default with
        {
            DecompositionLevels = HtLevels,
            TileSize = new(HtTileSide, HtTileSide),
            HighThroughput = true,
            ColorTransform = true,
        };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Automatic, Jpeg2000AlphaAssociation.None, ReadOnlyMemory<byte>.Empty);
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJp2(samples, in layout, in options, in file, output, CancellationToken.None);
        _highThroughput = output.WrittenSpan.ToArray();

        var planes = new Jpeg2000ComponentPlane[HyperPdfJpxPages.Rgb];
        _planes = new int[Jpeg2000Decoder.GetPlanarInformation(_reversible, planes, CancellationToken.None).SampleCount];
    }

    /// <summary>Decodes the 5/3 page to BGRA.</summary>
    /// <returns>The image.</returns>
    [Benchmark(Baseline = true)]
    public PdfImageData? Reversible() => JpxImageDecoder.Decode(_reversibleHeader, _reversible, 0, 0, _scratch, CancellationToken.None);

    /// <summary>Decodes the 9/7 page to BGRA.</summary>
    /// <returns>The image.</returns>
    [Benchmark]
    public PdfImageData? Irreversible() => JpxImageDecoder.Decode(_irreversibleHeader, _irreversible, 0, 0, _scratch, CancellationToken.None);

    /// <summary>Decodes the HTJ2K page to BGRA.</summary>
    /// <returns>The image.</returns>
    [Benchmark]
    public PdfImageData? HighThroughput() => JpxImageDecoder.Decode(_reversibleHeader, _highThroughput, 0, 0, _scratch, CancellationToken.None);

    /// <summary>Decodes the 5/3 page to component planes with HyperCodecs alone, without the PDF colour conversion.</summary>
    /// <returns>The first sample.</returns>
    [Benchmark]
    public int ReversibleCodecOnly()
    {
        _ = Jpeg2000Decoder.DecodePlanar(_reversible, _planes, CancellationToken.None);
        return _planes[0];
    }

    /// <summary>Releases the scratch cache.</summary>
    [GlobalCleanup]
    public void Cleanup() => _scratch.Close();
}
