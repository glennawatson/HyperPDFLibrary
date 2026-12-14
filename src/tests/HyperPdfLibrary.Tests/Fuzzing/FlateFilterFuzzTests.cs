// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ordinary decoding and recovery when only the header of a zlib stream is damaged.</summary>
public sealed class FlateFilterFuzzTests
{
    /// <summary>The low nibble of this header byte names deflate; its other bits force the raw attempt to reject it.</summary>
    private const byte BadHeader = 0x78;

    /// <summary>The overloads without an owner preserve exact output and agree on completion.</summary>
    [Test]
    public void LocalDecodersAgree() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var encoded = default(PooledBuffer);
            var decoded = default(PooledBuffer);
            try
            {
                FlateFilter.Encode(bytes, ref encoded);
                FlateFilter.Decode(encoded.WrittenSpan, ref decoded);
                var first = decoded.WrittenSpan.SequenceEqual(bytes);
                decoded.Length = 0;
                return first && FlateFilter.TryDecode(encoded.WrittenSpan, ref decoded) && decoded.WrittenSpan.SequenceEqual(bytes);
            }
            finally
            {
                encoded.Dispose();
                decoded.Dispose();
            }
        });

    /// <summary>The alternative decoder keeps the first result if the second would exceed the recoverable ceiling.</summary>
    [Test]
    public void HeaderRetryPreservesLimitMode() =>
        Gen.Byte.Sample(static value =>
        {
            byte[] bytes = [value, value];
            var encoded = default(PooledBuffer);
            var output = new PooledBuffer(1) { Limit = new(1, false) };
            try
            {
                FlateFilter.Encode(bytes, ref encoded);
                var damaged = encoded.ToArray();
                damaged[0] = BadHeader;
                damaged[1] = 0;
                var complete = FlateFilter.TryDecode(damaged, ref output);
                if (complete || output.Length != 0)
                {
                    return false;
                }

                output.Limit = new(bytes.Length, false);
                output.WriteByte(value);
                return !FlateFilter.TryDecode(damaged, ref output) && output.WrittenSpan.SequenceEqual([value]);
            }
            finally
            {
                encoded.Dispose();
                output.Dispose();
            }
        });
}
