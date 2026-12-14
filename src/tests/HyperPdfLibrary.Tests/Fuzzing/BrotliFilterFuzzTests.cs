// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how Brotli handles an exactly full destination and an additional decoded byte.</summary>
public sealed class BrotliFilterFuzzTests
{
    /// <summary>Valid data round-trips and an extra byte is rejected without overwriting the accepted prefix.</summary>
    [Test]
    public void ExactLimitAndOverflow() =>
        Gen.Byte.Sample(static value =>
        {
            byte[] bytes = [value, value];
            var encoded = new byte[BrotliEncoder.GetMaxCompressedLength(bytes.Length)];
            var output = default(PooledBuffer);
            try
            {
                if (!BrotliEncoder.TryCompress(bytes, encoded, out var length))
                {
                    return false;
                }

                output.MaximumLength = bytes.Length;
                BrotliFilter.Decode(encoded.AsSpan(0, length), ref output);
                if (!output.WrittenSpan.SequenceEqual(bytes))
                {
                    return false;
                }

                try
                {
                    BrotliFilter.Decode(encoded.AsSpan(0, length), ref output);
                    return false;
                }
                catch (PdfException)
                {
                    return output.WrittenSpan.SequenceEqual(bytes);
                }
            }
            finally
            {
                output.Dispose();
            }
        });
}
