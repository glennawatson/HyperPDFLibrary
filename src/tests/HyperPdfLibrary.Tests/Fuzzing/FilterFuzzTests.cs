// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperCodecs.Compression;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Filters;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Random data through the stream filters: every encoder round-trips, and every decoder survives any input.</summary>
public sealed class FilterFuzzTests
{
    /// <summary>The largest predictor image side in the round trip.</summary>
    private const int MaximumSide = 48;

    /// <summary>The first PNG predictor value.</summary>
    private const int FirstPngPredictor = 10;

    /// <summary>The PNG predictor value that picks a filter per row.</summary>
    private const int OptimumPngPredictor = 15;

    /// <summary>The TIFF predictor value.</summary>
    private const int TiffPredictor = 2;

    /// <summary>The most colour components in a predictor image.</summary>
    private const int MaximumColors = 4;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The longest run in the run-shaped inputs.</summary>
    private const int MaximumRun = 300;

    /// <summary>The longest run in the LZW table-filling inputs.</summary>
    private const int MaximumLongRun = 4000;

    /// <summary>The largest /Predictor value the decoder fuzz tries; values past 15 are invalid.</summary>
    private const int MaximumPredictorValue = 16;

    /// <summary>The largest /Colors value the decoder fuzz tries.</summary>
    private const int MaximumColorsValue = 5;

    /// <summary>The largest /Columns value the decoder fuzz tries.</summary>
    private const int MaximumColumnsValue = 70;

    /// <summary>The longest chain of filters the decoder fuzz builds.</summary>
    private const int MaximumChain = 3;

    /// <summary>The filters that take bytes and give bytes, with no image codec behind them.</summary>
    private static readonly KnownName[] ByteFilters =
    [
        KnownName.ASCIIHexDecode,
        KnownName.ASCII85Decode,
        KnownName.LZWDecode,
        KnownName.FlateDecode,
        KnownName.RunLengthDecode,
        KnownName.BrotliDecode,
    ];

    /// <summary>The bits of a sample.</summary>
    private static readonly int[] SampleBits = [1, 2, 4, 8, 16];

    /// <summary>Gets bytes made of runs, which the run-length and dictionary coders treat differently from noise.</summary>
    private static Gen<byte[]> Runs { get; } =
        Gen.Select(Gen.Byte, Gen.Int[1, MaximumRun]).Array[0, 32].Select(static runs => runs.SelectMany(static run => Enumerable.Repeat(run.Item1, run.Item2)).ToArray());

    /// <summary>Gets long runs of few values, which fill the LZW table and reach its code width changes and resets.</summary>
    private static Gen<byte[]> LongRuns { get; } =
        Gen.Select(Gen.Byte[0, 3], Gen.Int[1, MaximumLongRun]).Array[1, 16].Select(static runs => runs.SelectMany(static run => Enumerable.Repeat(run.Item1, run.Item2)).ToArray());

    /// <summary>Gets an image for the predictors: any size, colour count and sample depth, with random samples.</summary>
    private static Gen<PredictorSample> PredictorImage { get; } =
        Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], Gen.Int[1, MaximumColors], Gen.OneOf(SampleBits))
            .SelectMany(static ((int Columns, int Rows, int Colors, int Bits) shape) =>
                Gen.Byte.Array[RowBytes(shape.Columns, shape.Colors, shape.Bits) * shape.Rows]
                    .Select(samples => new PredictorSample(shape.Columns, shape.Rows, shape.Colors, shape.Bits, samples)));

    /// <summary>ASCIIHexDecode returns the bytes its encoder wrote.</summary>
    [Test]
    public void AsciiHexRoundTrips() =>
        FuzzInputs.Bytes.Sample(static bytes =>
            RoundTrip(static (input, ref output) => SpanFilterCoding.EncodeAsciiHex(input, ref output, CancellationToken.None), KnownName.ASCIIHexDecode, bytes));

    /// <summary>ASCII85Decode returns the bytes its encoder wrote.</summary>
    [Test]
    public void Ascii85RoundTrips() =>
        FuzzInputs.Bytes.Sample(static bytes =>
            RoundTrip(static (input, ref output) => SpanFilterCoding.EncodeAscii85(input, ref output, CancellationToken.None), KnownName.ASCII85Decode, bytes));

    /// <summary>RunLengthDecode returns the bytes its encoder wrote, for runs as well as noise.</summary>
    [Test]
    public void RunLengthRoundTrips() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (1, Runs)).Sample(static bytes =>
            RoundTrip(static (input, ref output) => SpanFilterCoding.EncodeRunLength(input, ref output, CancellationToken.None), KnownName.RunLengthDecode, bytes));

    /// <summary>FlateDecode returns the bytes its encoder wrote.</summary>
    [Test]
    public void FlateRoundTrips() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (1, Runs)).Sample(static bytes => RoundTrip(FlateFilter.Encode, KnownName.FlateDecode, bytes));

    /// <summary>LZWDecode returns the bytes its encoder wrote, with and without early change.</summary>
    [Test]
    public void LzwRoundTrips() =>
        Gen.Select(Gen.Frequency((1, FuzzInputs.Bytes), (1, Runs), (1, LongRuns)), Gen.Int[0, 1]).Sample(static (bytes, earlyChange) =>
        {
            var encoded = default(PooledBuffer);
            try
            {
                PdfLzw.EncodeTo(bytes, ref encoded, earlyChange, CancellationToken.None);
                var parameters = new PdfDictionary(null);
                parameters.Add(KnownName.EarlyChange, PdfValue.FromInteger(earlyChange));
                return FilterRoundTrip.Decode(KnownName.LZWDecode, parameters, encoded.ToArray()).AsSpan().SequenceEqual(bytes);
            }
            finally
            {
                encoded.Dispose();
            }
        });

    /// <summary>A PNG predictor of every kind is undone exactly by the predictor filter.</summary>
    [Test]
    public void PngPredictorRoundTrips() =>
        Gen.Select(PredictorImage, Gen.Int[FirstPngPredictor, OptimumPngPredictor]).Sample(static (image, predictor) =>
        {
            var encoded = default(PooledBuffer);
            try
            {
                PredictorTestEncoding.Encode(image.Samples, predictor, image.Columns, image.Colors, image.Bits, ref encoded);
                return Unpredict(image, predictor, encoded.ToArray()).AsSpan().SequenceEqual(image.Samples);
            }
            finally
            {
                encoded.Dispose();
            }
        });

    /// <summary>The TIFF predictor is undone exactly by the predictor filter.</summary>
    [Test]
    public void TiffPredictorRoundTrips() =>
        PredictorImage.Sample(static image =>
        {
            var encoded = default(PooledBuffer);
            try
            {
                PredictorTestEncoding.Encode(image.Samples, TiffPredictor, image.Columns, image.Colors, image.Bits, ref encoded);
                return Unpredict(image, TiffPredictor, encoded.ToArray()).AsSpan().SequenceEqual(image.Samples);
            }
            finally
            {
                encoded.Dispose();
            }
        });

    /// <summary>Any bytes through any chain of byte filters, with any predictor, decode or fail with a <see cref="PdfException"/>.</summary>
    [Test]
    public void DecodersSurviveAnyInput() =>
        Gen.Select(
            FuzzInputs.Bytes,
            Gen.OneOf(ByteFilters).Array[1, MaximumChain],
            Gen.Int[0, MaximumPredictorValue],
            Gen.Int[0, MaximumColorsValue],
            Gen.Int[-1, MaximumColumnsValue]).Sample(static (bytes, filters, predictor, colors, columns) =>
        {
            using var budget = FuzzInputs.Budget();
            var names = new PdfValue[filters.Length];
            var parameters = new PdfValue[filters.Length];
            for (var i = 0; i < filters.Length; i++)
            {
                names[i] = PdfValue.FromName(filters[i]);
                var dictionary = new PdfDictionary(null);
                dictionary.Add(KnownName.Predictor, PdfValue.FromInteger(predictor));
                dictionary.Add(KnownName.Colors, PdfValue.FromInteger(colors));
                dictionary.Add(KnownName.Columns, PdfValue.FromInteger(columns));
                parameters[i] = PdfValue.FromDictionary(dictionary);
            }

            var token = budget.Token;
            FuzzInputs.RunAllowingRejection(() => Decode(bytes, names, parameters, token));
        });

    /// <summary>Gets the bytes in one row of a predictor image.</summary>
    /// <param name="columns">The width in pixels.</param>
    /// <param name="colors">The components per pixel.</param>
    /// <param name="bits">The bits per component.</param>
    /// <returns>The row length.</returns>
    private static int RowBytes(int columns, int colors, int bits) => ((columns * colors * bits) + ByteBits - 1) / ByteBits;

    /// <summary>Encodes bytes and decodes them through the named filter.</summary>
    /// <param name="encode">The encoder.</param>
    /// <param name="filter">The filter that undoes it.</param>
    /// <param name="bytes">The bytes.</param>
    /// <returns>Whether the decoded bytes match.</returns>
    private static bool RoundTrip(FilterEncode encode, KnownName filter, byte[] bytes) =>
        FilterRoundTrip.Decode(filter, FilterRoundTrip.Encode(encode, bytes)).AsSpan().SequenceEqual(bytes);

    /// <summary>Decodes bytes through a chain of filters and drops the output.</summary>
    /// <param name="bytes">The encoded bytes.</param>
    /// <param name="names">The filter names.</param>
    /// <param name="parameters">The decode parameters, one per filter.</param>
    /// <param name="cancellationToken">Stops a decode that runs past the input budget.</param>
    private static void Decode(byte[] bytes, PdfValue[] names, PdfValue[] parameters, CancellationToken cancellationToken)
    {
        var output = default(PooledBuffer);
        try
        {
            _ = PdfStreamDecoder.Apply(bytes, PdfValue.FromArray(new(null, names)), PdfValue.FromArray(new(null, parameters)), ref output, cancellationToken);
        }
        finally
        {
            output.Dispose();
        }
    }

    /// <summary>Undoes a predictor through the filter chain, as a stream with /DecodeParms would.</summary>
    /// <param name="image">The image the data was predicted from.</param>
    /// <param name="predictor">The /Predictor value.</param>
    /// <param name="predicted">The predicted rows.</param>
    /// <returns>The samples.</returns>
    private static byte[] Unpredict(PredictorSample image, int predictor, byte[] predicted)
    {
        var parameters = new PdfDictionary(null);
        parameters.Add(KnownName.Predictor, PdfValue.FromInteger(predictor));
        parameters.Add(KnownName.Colors, PdfValue.FromInteger(image.Colors));
        parameters.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(image.Bits));
        parameters.Add(KnownName.Columns, PdfValue.FromInteger(image.Columns));
        return FilterRoundTrip.Decode(KnownName.FlateDecode, parameters, FilterRoundTrip.Encode(FlateFilter.Encode, predicted));
    }

    /// <summary>An image for the predictor round trips.</summary>
    /// <param name="Columns">The width in pixels.</param>
    /// <param name="Rows">The height in pixels.</param>
    /// <param name="Colors">The colour components per pixel.</param>
    /// <param name="Bits">The bits per component.</param>
    /// <param name="Samples">The packed rows.</param>
    private sealed record PredictorSample(int Columns, int Rows, int Colors, int Bits, byte[] Samples);
}
