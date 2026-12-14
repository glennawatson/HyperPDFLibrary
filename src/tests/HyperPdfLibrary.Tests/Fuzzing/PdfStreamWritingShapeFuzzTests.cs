// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a rewritten stream decodes to the bytes it held, whatever its filters and the stream settings.</summary>
public sealed class PdfStreamWritingShapeFuzzTests
{
    /// <summary>The number of generated streams.</summary>
    private const int Samples = 600;

    /// <summary>The longest generated block of bytes.</summary>
    private const int BlockLength = 16;

    /// <summary>The most times a block repeats.</summary>
    private const int Repeats = 40;

    /// <summary>A cut stream keeps this fraction of its bytes.</summary>
    private const int Half = 2;

    /// <summary>How the source stream is filtered.</summary>
    private enum Shape
    {
        /// <summary>No filter.</summary>
        Plain = 0,

        /// <summary>Flate compressed.</summary>
        Flate = 1,

        /// <summary>Flate cut short, so reading repairs it.</summary>
        CutFlate = 2,

        /// <summary>Flate inside ASCII85.</summary>
        ArmouredFlate = 3,

        /// <summary>Hexadecimal text.</summary>
        Hex = 4,

        /// <summary>An image filter the writer leaves alone.</summary>
        Image = 5,

        /// <summary>A chain holding an image filter.</summary>
        ImageChain = 6,

        /// <summary>An empty filter array.</summary>
        EmptyChain = 7,

        /// <summary>Decode parameters with no filter.</summary>
        ParametersOnly = 8,

        /// <summary>Data held in another file.</summary>
        External = 9,

        /// <summary>Flate with data held in another file.</summary>
        ExternalFlate = 10,
    }

    /// <summary>Every rewrite keeps the decoded bytes, and an uncompressed save drops the byte filters.</summary>
    [Test]
    public void RewritingKeepsTheDecodedBytes() =>
        Gen.Select(
            Gen.Enum<Shape>(),
            Gen.Enum<PdfStreamMode>(),
            Gen.Enum<PdfStreamEncoding>(),
            Gen.Bool,
            Gen.Byte.Array[0, BlockLength],
            Gen.Int[0, Repeats]).Sample(
            static (shape, mode, encoding, metadata, block, repeats) =>
            {
                var data = Repeat(block, repeats);
                using var store = StoreOpening.Open(TestPdf.Create(1), null);
                var stream = Create(store, shape, data, metadata);
                var expected = stream.DecodeToArray();
                var id = StoreEditing.Add(store, PdfValue.FromStream(stream));
                var catalog = store.Catalog.Clone();
                catalog.Set(store.Names.Intern("Extra"u8), PdfValue.FromReference(id));
                StoreEditing.Replace(store, store.Trailer.GetRaw(KnownName.Root).AsReference(), PdfValue.FromDictionary(catalog));
                var options = PdfCompactOptions.Classic with { StreamMode = mode, RecompressEncoding = encoding };
                using var saved = StoreOpening.Open(PdfCompactWriter.Save(store, options), null);
                var written = saved.Catalog.GetStream(saved.Names.Intern("Extra"u8))!;
                var plain = mode == PdfStreamMode.Uncompressed && !metadata && shape is Shape.Flate or Shape.ArmouredFlate or Shape.Hex;
                return written.DecodeToArray().AsSpan().SequenceEqual(expected) && (!plain || !written.Dictionary.ContainsKey(KnownName.Filter));
            },
            iter: Samples);

    /// <summary>A stream that must not be encrypted is written whole in every mode.</summary>
    [Test]
    public void UnencryptedStreamsAreWrittenWhole() =>
        Gen.Select(Gen.Enum<Shape>(), Gen.Enum<PdfStreamMode>(), Gen.Enum<PdfStreamEncoding>(), Gen.Byte.Array[0, BlockLength], Gen.Int[0, Repeats]).Sample(
            static (shape, mode, encoding, block, repeats) =>
            {
                using var store = StoreOpening.Open(TestPdf.Create(1), null);
                var stream = Create(store, shape, Repeat(block, repeats), false);
                var writer = new PdfObjectWriter(store.Names, null);
                try
                {
                    PdfStreamWriting.Write(ref writer, PdfValue.FromStream(stream), stream, new(1, 0), false, new(mode, PdfCompressionLevel.Balanced, encoding));
                    var written = writer.WrittenSpan;
                    return written.StartsWith("1 0 obj"u8) && written.EndsWith("endobj\n"u8);
                }
                finally
                {
                    writer.Dispose();
                }
            },
            iter: Samples);

    /// <summary>Repeats a block, so some streams compress and some do not.</summary>
    /// <param name="block">The block.</param>
    /// <param name="repeats">The count.</param>
    /// <returns>The data.</returns>
    private static byte[] Repeat(byte[] block, int repeats)
    {
        var data = new byte[block.Length * repeats];
        for (var i = 0; i < repeats; i++)
        {
            block.CopyTo(data, i * block.Length);
        }

        return data;
    }

    /// <summary>Builds a stream of one shape.</summary>
    /// <param name="store">The owning document.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="data">The plain bytes.</param>
    /// <param name="metadata">Whether it is a metadata stream.</param>
    /// <returns>The stream.</returns>
    private static PdfStream Create(PdfObjectStore store, Shape shape, byte[] data, bool metadata)
    {
        var dictionary = new PdfDictionary(store, 0);
        if (metadata)
        {
            dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.Metadata));
        }

        if (shape is Shape.External or Shape.ExternalFlate)
        {
            dictionary.Set(KnownName.F, PdfValue.FromString("other.bin"u8.ToArray()));
        }

        SetFilter(store, dictionary, shape);
        return new(dictionary, Encode(shape, data));
    }

    /// <summary>Names the filters of a shape.</summary>
    /// <param name="store">The owning document.</param>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="shape">The shape.</param>
    private static void SetFilter(PdfObjectStore store, PdfDictionary dictionary, Shape shape)
    {
        switch (shape)
        {
            case Shape.Flate or Shape.CutFlate or Shape.ExternalFlate:
                {
                    dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.FlateDecode));
                    break;
                }

            case Shape.ArmouredFlate:
                {
                    dictionary.Set(KnownName.Filter, Chain(store, KnownName.ASCII85Decode, KnownName.FlateDecode));
                    break;
                }

            case Shape.Hex:
                {
                    dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.ASCIIHexDecode));
                    break;
                }

            case Shape.Image:
                {
                    dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.DCTDecode));
                    break;
                }

            case Shape.ImageChain:
                {
                    dictionary.Set(KnownName.Filter, Chain(store, KnownName.FlateDecode, KnownName.DCTDecode));
                    break;
                }

            case Shape.EmptyChain:
                {
                    dictionary.Set(KnownName.Filter, PdfValue.FromArray(new(store)));
                    break;
                }

            case Shape.ParametersOnly:
                {
                    dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(new(store, 0)));
                    break;
                }

            default:
                {
                    // The plain and external shapes name no filter.
                    break;
                }
        }
    }

    /// <summary>Makes an array of two filter names.</summary>
    /// <param name="store">The owning document.</param>
    /// <param name="first">The outer filter.</param>
    /// <param name="second">The inner filter.</param>
    /// <returns>The array.</returns>
    private static PdfValue Chain(PdfObjectStore store, KnownName first, KnownName second) =>
        PdfValue.FromArray(new(store, [PdfValue.FromName(first), PdfValue.FromName(second)]));

    /// <summary>Encodes the plain bytes as a shape stores them.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="data">The plain bytes.</param>
    /// <returns>The stored bytes.</returns>
    private static byte[] Encode(Shape shape, byte[] data)
    {
        var encoding = shape switch
        {
            Shape.Flate or Shape.CutFlate or Shape.ExternalFlate or Shape.ImageChain => PdfStreamEncoding.Flate,
            Shape.ArmouredFlate => PdfStreamEncoding.FlateAscii85,
            Shape.Hex => PdfStreamEncoding.FlateAsciiHex,
            _ => (PdfStreamEncoding?)null,
        };
        if (encoding is not { } chosen)
        {
            return data;
        }

        var output = default(PooledBuffer);
        try
        {
            if (shape == Shape.Hex)
            {
                SpanFilterCoding.EncodeAsciiHex(data, ref output, CancellationToken.None);
            }
            else
            {
                StreamEncoder.Encode(chosen, data, PdfCompressionLevel.Balanced, ref output, CancellationToken.None);
            }

            var bytes = output.ToArray();
            return shape == Shape.CutFlate ? bytes.AsSpan(0, bytes.Length / Half).ToArray() : bytes;
        }
        finally
        {
            output.Dispose();
        }
    }
}
