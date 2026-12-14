// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Tests.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that any 1-bit image, stored plain, as fax data or damaged, is recoded to the declared size or left alone.</summary>
public sealed class BilevelRecoderFuzzTests
{
    /// <summary>The number of generated images to recode.</summary>
    private const int Samples = 1500;

    /// <summary>One roll in this many, plus one, takes an awkward choice.</summary>
    private const int Rarely = 4;

    /// <summary>The number of independent awkward choices.</summary>
    private const int Choices = 3;

    /// <summary>Divides data in two.</summary>
    private const int Halves = 2;

    /// <summary>The most bytes of noise given as fax data.</summary>
    private const int MostNoise = 200;

    /// <summary>The page sides: tiny, odd and large enough to compress.</summary>
    private static readonly int[] Sides = [1, 9, 64, 257];

    /// <summary>Sides large enough that half the data cannot hold the whole page.</summary>
    private static readonly int[] LargeSides = [64, 257];

    /// <summary>The K values of a fax filter: Group 4 and one dimensional Group 3.</summary>
    private static readonly int[] KValues = [-1, 0];

    /// <summary>How an image is stored.</summary>
    private enum Storage
    {
        /// <summary>Packed rows.</summary>
        Plain = 0,

        /// <summary>Group 4 fax data.</summary>
        Fax = 1,

        /// <summary>Bytes that are no fax data, declared as fax.</summary>
        BadFax = 2,

        /// <summary>Declared as JPEG.</summary>
        Jpeg = 3,

        /// <summary>Fax data without the end marker the filter expects.</summary>
        Unterminated = 4,
    }

    /// <summary>A recoded image has the declared size; anything unreadable is left alone.</summary>
    [Test]
    public void ImagesAreRecodedOrLeftAlone()
    {
        var awkward = Gen.Int[0, Rarely].Select(static roll => roll == 0).Array[Choices];
        var shape = Gen.Select(Gen.OneOf(Sides), Gen.OneOf(Sides), Gen.Enum<Storage>(), Gen.OneOf(KValues), Gen.Byte);
        Gen.Select(shape, awkward, Gen.Bool, Gen.Enum<PdfJbig2Mode>()).Sample(
            static (image, choices, fax, jbig2) =>
            {
                var (width, height, storage, k, seed) = image;
                var size = new PixelSize(width, height, 1);
                var stream = Build(size, storage, k, seed, choices[0]);
                var codings = new BilevelCodings(fax, jbig2);
                var codec = ImageFilters.Codec(stream.Dictionary);
                var recoded = BilevelRecoder.Recode(stream, codec, size, codings, new(), CancellationToken.None);
                var target = new PixelSize(Math.Max(1, width / Halves), Math.Max(1, height / Halves), 1);
                var host = choices[1] ? new RefusingCodec() : null;
                var shrunk = BilevelRecoder.Downsample(stream, size, target, codings, host, new(), CancellationToken.None);
                return recoded.Stream is null == (recoded.Note.Length == 0)
                    && (shrunk.Stream is not { } small || small.Dictionary.GetInt32(KnownName.Width, 0) == target.Width);
            },
            iter: Samples);
    }

    /// <summary>Damaged fax data is left alone rather than recoded with its losses.</summary>
    [Test]
    public void DamagedFaxDataIsSurvived()
    {
        var noise = Gen.Byte.Array[0, MostNoise];
        Gen.Select(Gen.OneOf(Sides), Gen.OneOf(Sides), Gen.OneOf(KValues), noise, Gen.Bool).Sample(
            static (width, height, k, data, described) =>
            {
                var size = new PixelSize(width, height, 1);
                var dictionary = new PdfDictionary(null);
                dictionary.Set(KnownName.Width, PdfValue.FromInteger(width));
                dictionary.Set(KnownName.Height, PdfValue.FromInteger(height));
                dictionary.Set(KnownName.BitsPerComponent, PdfValue.FromInteger(1));
                dictionary.Set(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
                dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.CCITTFaxDecode));
                if (described)
                {
                    var parameters = new PdfDictionary(null);
                    parameters.Set(KnownName.K, PdfValue.FromInteger(k));
                    parameters.Set(KnownName.Columns, PdfValue.FromInteger(width));
                    parameters.Set(KnownName.DamagedRowsBeforeError, PdfValue.FromInteger(0));
                    dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
                }

                var codings = new BilevelCodings(true, PdfJbig2Mode.Off);
                var outcome = BilevelRecoder.Recode(new(dictionary, data), CodecKind.Fax, size, codings, new(), CancellationToken.None);
                return outcome.Stream is null == (outcome.Note.Length == 0) && BilevelRecoder.IsBilevel(dictionary);
            },
            iter: Samples);
    }

    /// <summary>Fax data that ends early is left alone: recoding it would turn the missing rows white for good.</summary>
    [Test]
    public void ShortFaxDataIsNeverRecoded() =>
        Gen.Select(Gen.OneOf(LargeSides), Gen.OneOf(KValues), Gen.Byte).Sample(
            static (side, k, seed) =>
            {
                var size = new PixelSize(side, side, 1);
                var stream = Build(size, Storage.Fax, k, seed, true);
                var codings = new BilevelCodings(true, PdfJbig2Mode.Lossless);
                return BilevelRecoder.Recode(stream, CodecKind.Fax, size, codings, new(), CancellationToken.None).Stream is null;
            },
            iter: Samples);

    /// <summary>Black and white greyscale samples pack to an image of the same size, or are left alone.</summary>
    [Test]
    public void GreySamplesPackToOneBit() =>
        Gen.Select(Gen.OneOf(Sides), Gen.OneOf(Sides), Gen.Bool).Sample(
            static (width, height, white) =>
            {
                var samples = new byte[width * height];
                samples.AsSpan().Fill(white ? byte.MaxValue : byte.MinValue);
                var codings = new BilevelCodings(true, PdfJbig2Mode.Off);
                var outcome = BilevelRecoder.PackAndCode(new(new(null), samples), samples, new(width, height, 1), codings, new(), CancellationToken.None);
                return outcome.Stream is null == (outcome.Note.Length == 0);
            },
            iter: Samples);

    /// <summary>Builds an image stream.</summary>
    /// <param name="size">The size.</param>
    /// <param name="storage">How it is stored.</param>
    /// <param name="k">The fax K value.</param>
    /// <param name="seed">Chooses the pixels.</param>
    /// <param name="cut">Whether the data is cut short.</param>
    /// <returns>The image.</returns>
    private static PdfStream Build(PixelSize size, Storage storage, int k, byte seed, bool cut)
    {
        var rows = BilevelTestPages.Text(new(size.Width, size.Height), new(1, seed, seed));
        var dictionary = new PdfDictionary(null);
        dictionary.Set(KnownName.Width, PdfValue.FromInteger(size.Width));
        dictionary.Set(KnownName.Height, PdfValue.FromInteger(size.Height));
        dictionary.Set(KnownName.BitsPerComponent, PdfValue.FromInteger(1));
        dictionary.Set(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
        if (storage == Storage.Jpeg)
        {
            dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.DCTDecode));
        }

        if (storage is Storage.Fax or Storage.BadFax or Storage.Unterminated)
        {
            var parameters = new PdfDictionary(null);
            parameters.Set(KnownName.K, PdfValue.FromInteger(k));
            parameters.Set(KnownName.Columns, PdfValue.FromInteger(size.Width));
            parameters.Set(KnownName.Rows, PdfValue.FromInteger(size.Height));
            dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.CCITTFaxDecode));
            dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(parameters));
        }

        var data = storage switch
        {
            Storage.Fax => Fax(rows, size, k, true),
            Storage.Unterminated => Fax(rows, size, k, false),
            Storage.BadFax => [seed, seed, 0, seed],
            _ => rows,
        };
        return new(dictionary, cut ? data[..(data.Length / Halves)] : data);
    }

    /// <summary>Codes rows as fax data.</summary>
    /// <param name="rows">The packed rows.</param>
    /// <param name="size">The size.</param>
    /// <param name="k">The fax K value.</param>
    /// <param name="marked">Whether to write the end of block marker.</param>
    /// <returns>The data.</returns>
    private static byte[] Fax(byte[] rows, PixelSize size, int k, bool marked)
    {
        var fax = default(PooledBuffer);
        try
        {
            var options = new CcittPdfFaxOptions(new(size.Width, size.Height), k, false, false, marked, false);
            CcittFax.EncodePdf(rows.AsSpan(0, options.PackedByteCount), options, ref fax, CancellationToken.None);
            return fax.WrittenSpan.ToArray();
        }
        finally
        {
            fax.Dispose();
        }
    }

    /// <summary>A host codec that declines to resample.</summary>
    private sealed class RefusingCodec : IPdfImageCodec
    {
        /// <inheritdoc/>
        public bool TryDecodeJpeg(ReadOnlySpan<byte> encoded, PdfImagePixelLayout layout, Span<byte> pixels) => false;

        /// <inheritdoc/>
        public byte[]? EncodeJpeg(ReadOnlySpan<byte> pixels, PdfImagePixelLayout layout, int quality) => null;

        /// <inheritdoc/>
        public bool Resample(ReadOnlySpan<byte> source, PdfImagePixelLayout layout, int width, int height, Span<byte> output) => false;
    }
}
