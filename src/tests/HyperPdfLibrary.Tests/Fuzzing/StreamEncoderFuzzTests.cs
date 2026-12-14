// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks written filter chains against the stream reader and the encoding restrictions of declared standards.</summary>
public sealed class StreamEncoderFuzzTests
{
    /// <summary>Each filter dictionary describes exactly the bytes emitted and carries no stale decoding parameters.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [Test]
    public void EveryEncodingRoundTrips(CancellationToken cancellationToken) =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf(Enum.GetValues<PdfCompressionLevel>()), Gen.Bool).Sample((bytes, level, claims) =>
        {
            foreach (var requested in Enum.GetValues<PdfStreamEncoding>())
            {
                var encoding = StreamEncoder.ForClaim(requested, claims);
                var lzw = requested is PdfStreamEncoding.Lzw or PdfStreamEncoding.LzwAscii85;
                var text = requested is PdfStreamEncoding.LzwAscii85 or PdfStreamEncoding.FlateAscii85 or PdfStreamEncoding.FlateAsciiHex;
                if (StreamEncoder.UsesLzw(encoding) != (lzw && !claims) || StreamEncoder.IsTextArmoured(encoding) != text)
                {
                    return false;
                }

                var dictionary = new PdfDictionary(null);
                dictionary.Set(KnownName.DecodeParms, PdfValue.FromDictionary(new(null)));
                var output = default(PooledBuffer);
                try
                {
                    StreamEncoder.Encode(encoding, bytes, level, ref output, cancellationToken);
                    StreamEncoder.SetFilters(dictionary, encoding);
                    if (dictionary.ContainsKey(KnownName.DecodeParms) || !new PdfStream(dictionary, output.WrittenSpan.ToArray()).DecodeToArray(cancellationToken).AsSpan().SequenceEqual(bytes))
                    {
                        return false;
                    }
                }
                finally
                {
                    output.Dispose();
                }
            }

            return true;
        });
}
