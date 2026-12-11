// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Tests.Filters;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>
/// Codes and reads a text-like one-bit page (200 dpi A4) through the PDF paths: the optimiser's bilevel encoder choosing
/// between Group 4 and Flate, and also JBIG2, and the image decoder reading Group 4, Group 3 and JBIG2 image streams.
/// </summary>
public class HyperPdfBilevelImageBenchmarks
{
    /// <summary>The page width in pixels.</summary>
    private const int Width = 1654;

    /// <summary>The page height in pixels.</summary>
    private const int Height = 2339;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes in a row of the page.</summary>
    private const int Stride = (Width + ByteBits - 1) / ByteBits;

    /// <summary>The distance between text lines in pixels.</summary>
    private const int LineSpacing = 48;

    /// <summary>The height of a text line in pixels.</summary>
    private const int LineHeight = 24;

    /// <summary>The left margin in pixels.</summary>
    private const int Margin = 100;

    /// <summary>The seed of the glyph widths.</summary>
    private const uint Seed = 0x1B873593;

    /// <summary>The widest glyph in pixels.</summary>
    private const int MaxGlyph = 12;

    /// <summary>The widest gap between glyphs in pixels.</summary>
    private const int MaxGap = 8;

    /// <summary>The distance between the starts of two glyph slots in pixels.</summary>
    private const int GlyphPitch = MaxGlyph + MaxGap + 1;

    /// <summary>The scratch cache the encoder borrows from.</summary>
    private readonly ScratchPools _scratch = new();

    /// <summary>The page rows, one bit per pixel, set where the page is white.</summary>
    private byte[] _rows = [];

    /// <summary>The unfiltered image dictionary the optimiser starts from.</summary>
    private PdfDictionary _dictionary = null!;

    /// <summary>The page as a Group 4 image stream.</summary>
    private PdfStream _group4 = null!;

    /// <summary>The page as a Group 3 one-dimensional image stream.</summary>
    private PdfStream _group3 = null!;

    /// <summary>The page as a JBIG2 image stream.</summary>
    private PdfStream _jbig2 = null!;

    /// <summary>Builds the page and the image streams the decoder reads.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _rows = Page();
        _dictionary = Dictionary(null, null);
        _group4 = new(Dictionary(KnownName.CCITTFaxDecode, FaxParameters(-1)), Fax(-1));
        _group3 = new(Dictionary(KnownName.CCITTFaxDecode, FaxParameters(0)), Fax(0));
        var jbig2 = BilevelJbig2.Choose(_rows, Width, Height, PdfJbig2Mode.Lossless, long.MaxValue, CancellationToken.None)!;
        _jbig2 = new(Dictionary(KnownName.JBIG2Decode, null), jbig2.Data);
    }

    /// <summary>Lets the optimiser choose between Group 4 and Flate for the page.</summary>
    /// <returns>The coding chosen.</returns>
    [Benchmark(Baseline = true)]
    public string? OptimizeAsFaxOrFlate() =>
        BilevelEncoder.Encode(_dictionary, _rows, new(Width, Height, 1), long.MaxValue, new(true, PdfJbig2Mode.Off), _scratch, CancellationToken.None)?.Coding;

    /// <summary>Lets the optimiser choose between Group 4, Flate and lossless JBIG2 for the page.</summary>
    /// <returns>The coding chosen.</returns>
    [Benchmark]
    public string? OptimizeWithJbig2() =>
        BilevelEncoder.Encode(_dictionary, _rows, new(Width, Height, 1), long.MaxValue, new(true, PdfJbig2Mode.Lossless), _scratch, CancellationToken.None)?.Coding;

    /// <summary>Decodes the Group 4 image stream.</summary>
    /// <returns>The image.</returns>
    [Benchmark]
    public PdfImageData? DecodeGroup4() => PdfImageDecoder.Decode(_group4);

    /// <summary>Decodes the Group 3 one-dimensional image stream.</summary>
    /// <returns>The image.</returns>
    [Benchmark]
    public PdfImageData? DecodeGroup3OneDimensional() => PdfImageDecoder.Decode(_group3);

    /// <summary>Decodes the JBIG2 image stream.</summary>
    /// <returns>The image.</returns>
    [Benchmark]
    public PdfImageData? DecodeJbig2() => PdfImageDecoder.Decode(_jbig2);

    /// <summary>Releases the scratch cache.</summary>
    [GlobalCleanup]
    public void Cleanup() => _scratch.Close();

    /// <summary>Makes a page of black text lines, made of glyph boxes, on white.</summary>
    /// <returns>The packed rows, with 1 for white as a DeviceGray image stores them.</returns>
    private static byte[] Page()
    {
        var rows = new byte[Stride * Height];
        rows.AsSpan().Fill(byte.MaxValue);
        var random = new SampleRandom(Seed);
        for (var top = Margin; top + LineHeight < Height; top += LineSpacing)
        {
            for (var x = Margin; x < Width - Margin; x += GlyphPitch)
            {
                DrawGlyph(rows, x + random.Next(MaxGap), top, random);
            }
        }

        return rows;
    }

    /// <summary>Draws one black glyph box of random width on a text line.</summary>
    /// <param name="rows">The packed rows.</param>
    /// <param name="x">The left edge of the glyph.</param>
    /// <param name="top">The top of the text line.</param>
    /// <param name="random">The repeatable generator.</param>
    private static void DrawGlyph(byte[] rows, int x, int top, SampleRandom random)
    {
        var glyph = 1 + random.Next(MaxGlyph);
        for (var y = top; y < top + LineHeight; y++)
        {
            for (var dx = 0; dx < glyph && x + dx < Width; dx++)
            {
                rows[(y * Stride) + ((x + dx) / ByteBits)] &= (byte)~(1 << (ByteBits - 1 - ((x + dx) % ByteBits)));
            }
        }
    }

    /// <summary>Makes the /DecodeParms of a fax image with 1 bits white, the PDF default.</summary>
    /// <param name="k">The /K value.</param>
    /// <returns>The parameters.</returns>
    private static PdfDictionary FaxParameters(int k)
    {
        var parameters = new PdfDictionary(null);
        parameters.Add(KnownName.K, PdfValue.FromInteger(k));
        parameters.Add(KnownName.Columns, PdfValue.FromInteger(Width));
        parameters.Add(KnownName.Rows, PdfValue.FromInteger(Height));
        return parameters;
    }

    /// <summary>Makes a one-bit DeviceGray image dictionary.</summary>
    /// <param name="filter">The filter, or <see langword="null"/> for none.</param>
    /// <param name="parameters">The /DecodeParms, or <see langword="null"/> for none.</param>
    /// <returns>The dictionary.</returns>
    private static PdfDictionary Dictionary(KnownName? filter, PdfDictionary? parameters)
    {
        var dictionary = new PdfDictionary(null);
        dictionary.Add(KnownName.Type, PdfValue.FromName(KnownName.XObject));
        dictionary.Add(KnownName.Subtype, PdfValue.FromName(KnownName.Image));
        dictionary.Add(KnownName.Width, PdfValue.FromInteger(Width));
        dictionary.Add(KnownName.Height, PdfValue.FromInteger(Height));
        dictionary.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(1));
        dictionary.Add(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
        if (filter is { } name)
        {
            dictionary.Add(KnownName.Filter, PdfValue.FromName(name));
        }

        if (parameters is not null)
        {
            dictionary.Add(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
        }

        return dictionary;
    }

    /// <summary>Codes the page as fax data with the parameters <see cref="FaxParameters"/> describes.</summary>
    /// <param name="k">The /K value.</param>
    /// <returns>The coded data.</returns>
    private byte[] Fax(int k)
    {
        var options = CcittDecodeParameters.ForImage(FaxParameters(k), new(Width, Height));
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        HyperCodecs.Images.CcittFax.EncodePdf(_rows, options, output, CancellationToken.None);
        return output.WrittenSpan.ToArray();
    }
}
