// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that recompression only returns smaller Flate streams, over generated filters and data.</summary>
public sealed class StreamRecompressorFuzzTests
{
    /// <summary>The number of generated streams.</summary>
    private const int Samples = 1500;

    /// <summary>The longest generated data.</summary>
    private const int Longest = 400;

    /// <summary>The filter names generated.</summary>
    private static readonly KnownName[] Filters =
    [
        KnownName.FlateDecode,
        KnownName.Fl,
        KnownName.LZWDecode,
        KnownName.ASCIIHexDecode,
        KnownName.RunLengthDecode,
        KnownName.DCTDecode,
    ];

    /// <summary>How the decode parameters are written.</summary>
    private enum Parms
    {
        /// <summary>Not written.</summary>
        None = 0,

        /// <summary>A dictionary.</summary>
        Dictionary = 1,

        /// <summary>An array holding a dictionary.</summary>
        Array = 2,
    }

    /// <summary>How the stream dictionary is marked.</summary>
    private enum Mark
    {
        /// <summary>An ordinary stream.</summary>
        Ordinary = 0,

        /// <summary>A metadata stream.</summary>
        Metadata = 1,

        /// <summary>A stream kept in another file.</summary>
        External = 2,
    }

    /// <summary>A recompressed stream is a smaller Flate stream; metadata and external streams are never touched.</summary>
    [Test]
    public void ResultsAreSmallerFlateStreams()
    {
        var data = Gen.Select(Gen.Byte, Gen.Int[0, Longest], Gen.Bool, Data);
        Gen.Select(data, Gen.OneOf(Filters).Array[0, 2], Gen.Enum<Parms>(), Gen.Enum<Mark>(), Gen.Bool).Sample(Shrinks, iter: Samples);
    }

    /// <summary>A stream already compressed at the smallest level is left as it is.</summary>
    [Test]
    public void BestCompressedStreamsAreKept() =>
        Gen.Select(Gen.Byte, Gen.Int[0, Longest], Gen.Bool).Sample(
            static (seed, length, repeated) =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                var store = document.Objects;
                var compressed = default(PooledBuffer);
                StreamRecompressor.Deflate(Data(seed, length, repeated), ref compressed);
                var dictionary = new PdfDictionary(store);
                dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.FlateDecode));
                var stream = new PdfStream(dictionary, compressed.ToArray());
                compressed.Dispose();

                return StreamRecompressor.TryRecompress(stream, PdfCompressionLevel.Smallest, store.ScratchPools, CancellationToken.None) is null;
            },
            iter: Longest);

    /// <summary>Makes data that compresses well or badly.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="length">The length.</param>
    /// <param name="repeated">Whether every byte is the same.</param>
    /// <returns>The data.</returns>
    private static byte[] Data(byte seed, int length, bool repeated)
    {
        var data = new byte[length];
        var state = seed + 1U;
        for (var i = 0; i < length; i++)
        {
            state ^= state << 13;
            state ^= state >> 7;
            data[i] = repeated ? seed : (byte)state;
        }

        return data;
    }

    /// <summary>Recompresses one stream.</summary>
    /// <param name="data">The stored bytes.</param>
    /// <param name="filters">The filter names.</param>
    /// <param name="parms">The decode parameters.</param>
    /// <param name="mark">The kind of stream.</param>
    /// <param name="chain">Whether a single filter is written as an array.</param>
    /// <returns><see langword="true"/> when the result is acceptable.</returns>
    private static bool Shrinks(byte[] data, KnownName[] filters, Parms parms, Mark mark, bool chain)
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var store = document.Objects;
        var dictionary = new PdfDictionary(store);
        if (filters.Length > 0)
        {
            var names = filters.Select(static f => PdfValue.FromName(f)).ToArray();
            dictionary.Set(KnownName.Filter, filters.Length == 1 && !chain ? names[0] : PdfValue.FromArray(new(store, names)));
        }

        if (parms != Parms.None)
        {
            var value = PdfValue.FromDictionary(new(store));
            dictionary.Set(KnownName.DecodeParms, parms == Parms.Array ? PdfValue.FromArray(new(store, [value])) : value);
        }

        if (mark != Mark.Ordinary)
        {
            dictionary.Set(mark == Mark.Metadata ? KnownName.Type : KnownName.F, PdfValue.FromName(KnownName.Metadata));
        }

        var stream = new PdfStream(dictionary, data);
        var smaller = StreamRecompressor.TryRecompress(stream, PdfCompressionLevel.Balanced, store.ScratchPools, CancellationToken.None);
        return smaller is null || (mark == Mark.Ordinary && smaller.RawLength < data.Length);
    }
}
