// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperPdfLibrary.Compat;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks read-only streams over sliced arrays and memory that does not expose its backing array.</summary>
public sealed class MemoryStreamsFuzzTests
{
    /// <summary>The stream exposes exactly the selected bytes regardless of how the memory is backed.</summary>
    [Test]
    public void StreamIsLimitedToSlice() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (bytes, start, count, managed) =>
        {
            using var manager = new ByteMemory(bytes);
            var memory = managed ? manager.Memory : bytes.AsMemory();
            var offset = start % (memory.Length + 1);
            var slice = memory.Slice(offset, Math.Min(count, memory.Length - offset));
            using var stream = MemoryStreams.OpenRead(slice);
            var actual = new byte[slice.Length];
            stream.ReadExactly(actual);
            return stream.CanRead && !stream.CanWrite && stream.Length == slice.Length && stream.ReadByte() == -1
                && actual.AsSpan().SequenceEqual(slice.Span);
        });

    /// <summary>A memory manager that supplies a span but does not expose an array segment.</summary>
    /// <param name="bytes">The backing storage.</param>
    internal sealed class ByteMemory(byte[] bytes) : MemoryManager<byte>
    {
        /// <inheritdoc/>
        public override Span<byte> GetSpan() => bytes;

        /// <inheritdoc/>
        public override MemoryHandle Pin(int elementIndex = 0) => bytes.AsMemory(elementIndex).Pin();

        /// <inheritdoc/>
        public override void Unpin()
        {
            // The memory handle owns the pin.
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            // The backing array is managed.
        }
    }
}
