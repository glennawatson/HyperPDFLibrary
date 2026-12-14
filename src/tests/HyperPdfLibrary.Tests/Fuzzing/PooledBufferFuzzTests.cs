// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks reservation, ownership transfer and logical bounds independently of the physical pool size.</summary>
public sealed class PooledBufferFuzzTests
{
    /// <summary>Both an unset bound and a reset bound allow writes up to the general-purpose ceiling.</summary>
    [Test]
    public void ZeroRestoresDefaultLimit() =>
        Gen.Byte.Sample(static value =>
        {
            var output = new PooledBuffer(1);
            try
            {
                var original = output.MaximumLength;
                output.MaximumLength = 1;
                output.WriteByte(value);
                output.MaximumLength = 0;
                output.WriteByte(value);
                return original == PdfLimits.MaxDecodedLength && output.MaximumLength == original
                    && output.WrittenSpan.SequenceEqual([value, value]);
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>A buffer can reserve space, hand off its array and immediately be reused without stale bytes.</summary>
    [Test]
    public void ReserveAndTransfer() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var output = default(PooledBuffer);
            try
            {
                if (!output.WrittenMemory.IsEmpty || output.TakeArray(out var empty) is not null || empty != 0)
                {
                    return false;
                }

                output.MaximumLength = bytes.Length + 1;
                output.Reserve(0);
                output.Reserve(1);
                output.Reserve(1);
                output.Reserve(int.MaxValue);
                bytes.CopyTo(output.GetMemory(bytes.Length));
                output.Advance(bytes.Length);
                output.WriteByte(1);
                output.Write([]);
                var memoryMatches = output.WrittenMemory.Span.SequenceEqual(output.WrittenSpan);
                var rented = output.TakeArray(out var length)!;
                try
                {
                    return memoryMatches && length == bytes.Length + 1 && rented[length - 1] == 1 && rented.AsSpan(0, bytes.Length).SequenceEqual(bytes)
                        && output.Length == 0 && output.WrittenMemory.IsEmpty;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(rented);
                }
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>The general and per-document bounds give their respective errors before renting storage.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task LimitErrorsMatchMode() =>
        Gen.Byte.SampleAsync(static async extra =>
        {
            await Assert.That(() => CheckLimit(extra, false)).Throws<InvalidDataException>();
            await Assert.That(() => CheckLimit(extra, true)).Throws<PdfException>();
        });

    /// <summary>Requests more than the active output limit with no existing allocation.</summary>
    /// <param name="extra">The amount above the minimum bound.</param>
    /// <param name="configured">Whether to apply a document-specific limit.</param>
    private static void CheckLimit(byte extra, bool configured)
    {
        var buffer = default(PooledBuffer);
        try
        {
            buffer.MaximumLength = configured ? extra + 1 : 0;
            _ = buffer.GetMemory(buffer.MaximumLength + 1);
        }
        finally
        {
            buffer.Dispose();
        }
    }
}
