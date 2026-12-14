// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks content assembly when a backing stream becomes readable again after a failed lookup.</summary>
public sealed class PdfAStreamDecodesFuzzTests
{
    /// <summary>Content assembly retries a failed read and appends a separator after each stream in an array, but not after a nonstream or a single stream.</summary>
    [Test]
    public void AppendRetriesTheDecoderAndPreservesSeparators() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (value, interrupted, multiple) =>
        {
            using var input = new RetryStream(value) { InterruptRead = interrupted };
            using var source = new StreamPdfByteSource(input);
            var stream = new PdfStream(new(null), source, 0, 1, default, false);
            using var budget = FuzzInputs.Budget();
            var cached = new PdfAStreamDecodes();
            var firstRead = cached.TryGet(stream, budget.Token, out _);
            var raw = PdfValue.FromStream(stream);
            var buffer = default(PooledBuffer);
            try
            {
                cached.AppendContents(multiple ? PdfValue.FromArray(new(null, [default, raw, raw])) : raw, ref buffer, budget.Token);
                byte[] expected = multiple ? [value, (byte)'\n', value, (byte)'\n'] : [value];
                return firstRead != interrupted && buffer.WrittenSpan.SequenceEqual(expected);
            }
            finally
            {
                buffer.Dispose();
            }
        });

    /// <summary>A seekable input whose next seek can fail without changing its bytes.</summary>
    /// <param name="value">The file byte.</param>
    private sealed class RetryStream(byte value) : MemoryStream([value])
    {
        /// <inheritdoc/>
        public override long Position
        {
            get => base.Position;
            set
            {
                if (InterruptRead)
                {
                    InterruptRead = false;
                    throw new InvalidOperationException("The input is temporarily unavailable.");
                }

                base.Position = value;
            }
        }

        /// <summary>Gets or sets a value indicating whether the next seek fails.</summary>
        internal bool InterruptRead { get; set; }
    }
}
