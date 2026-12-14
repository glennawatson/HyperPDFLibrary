// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks transcoding of the nonstandard Brotli filter without decoding image data as pixels.</summary>
public sealed class BrotliRewriterFuzzTests
{
    /// <summary>A Brotli filter after an image codec cannot be emitted in a conforming PDF or silently dropped.</summary>
    [Test]
    public void DoesNotEmitBrotliAfterAnImageCodec() =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf(KnownName.DCTDecode, KnownName.CCITTFaxDecode, KnownName.JPXDecode, KnownName.JBIG2Decode)).Sample(static (bytes, codec) =>
        {
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.Filter, PdfValue.FromArray(new(null, [PdfValue.FromName(codec), PdfValue.FromName(KnownName.BrotliDecode)])));
            var output = default(PooledBuffer);
            try
            {
                if (!BrotliRewriter.UsesBrotli(dictionary))
                {
                    return false;
                }

                _ = BrotliRewriter.Rewrite(dictionary, bytes, ref output);
                return false;
            }
            catch (PdfException exception)
            {
                return exception.Error == PdfError.Format && output.Length == 0;
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>Image-only chains keep the remaining filter names and parameter positions even when the parameters run short.</summary>
    [Test]
    public void UntouchedFiltersKeepTheirParameters() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, single, complete) =>
        {
            var codec = PdfValue.FromName(KnownName.JPXDecode);
            var tail = PdfValue.FromName(KnownName.RunLengthDecode);
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.Filter, single ? codec : PdfValue.FromArray(new(null, [codec, tail])));
            var first = PdfValue.FromDictionary(new(null));
            var last = PdfValue.FromDictionary(new(null));
            dictionary.Set(KnownName.DecodeParms, single ? first : PdfValue.FromArray(new(null, complete ? [first, last] : [first])));
            var output = default(PooledBuffer);
            try
            {
                var result = BrotliRewriter.Rewrite(dictionary, bytes, ref output);
                var filters = result.GetArray(KnownName.Filter);
                var parms = result.GetArray(KnownName.DecodeParms);
                var matched = single
                    ? result.Get(KnownName.Filter) == codec && result.Get(KnownName.DecodeParms) == first
                    : filters!.Get(0) == codec && filters.Get(1) == tail && parms!.Get(0) == first && parms.Get(1) == (complete ? last : PdfValue.Null);
                return matched && !BrotliRewriter.UsesBrotli(result) && output.WrittenSpan.SequenceEqual(bytes);
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>Plain streams become Flate. Image streams retain the bytes for the image codec and only its decoding parameters.</summary>
    [Test]
    public void RewritePreservesDataAndImageParameters() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (bytes, image, parameters) =>
        {
            var dictionary = new PdfDictionary(null);
            var brotli = PdfValue.FromName(KnownName.BrotliDecode);
            var codec = PdfValue.FromName(KnownName.DCTDecode);
            var imageParms = PdfValue.FromDictionary(new(null));
            dictionary.Set(KnownName.Filter, image ? PdfValue.FromArray(new(null, [brotli, codec])) : brotli);
            dictionary.Set(KnownName.Length, PdfValue.FromInteger(bytes.Length));
            if (parameters)
            {
                dictionary.Set(KnownName.DecodeParms, PdfValue.FromArray(new(null, [default, imageParms])));
            }

            var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(bytes.Length)];
            var output = default(PooledBuffer);
            try
            {
                if (!BrotliEncoder.TryCompress(bytes, buffer, out var length) || !BrotliRewriter.UsesBrotli(dictionary))
                {
                    return false;
                }

                var rewritten = BrotliRewriter.Rewrite(dictionary, buffer.AsSpan(0, length), ref output);
                var expected = image ? KnownName.DCTDecode : KnownName.FlateDecode;
                if (BrotliRewriter.UsesBrotli(rewritten) || rewritten.ContainsKey(KnownName.Length) || !rewritten.IsName(KnownName.Filter, expected))
                {
                    return false;
                }

                var decoded = image ? output.ToArray() : new PdfStream(rewritten, output.ToArray()).DecodeToArray();
                return decoded.AsSpan().SequenceEqual(bytes) && rewritten.ContainsKey(KnownName.DecodeParms) == (parameters && image)
                    && (!image || !parameters || rewritten.Get(KnownName.DecodeParms) == imageParms)
                    && dictionary.ContainsKey(KnownName.Length) && BrotliRewriter.UsesBrotli(dictionary);
            }
            finally
            {
                output.Dispose();
            }
        });
}
