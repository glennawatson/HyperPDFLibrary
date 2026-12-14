// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks append, growth and reuse against a contiguous array.</summary>
public sealed class TextBufferFuzzTests
{
    /// <summary>Rejected requests leave the previously appended items readable and in order.</summary>
    [Test]
    public void AppendsPreservePreviouslyWrittenItems() => FuzzInputs.Bytes.Sample(static bytes =>
    {
        var buffer = new TextBuffer<byte>(1);
        try
        {
            buffer.Append(1)[0] = byte.MaxValue;
            buffer.Append(1)[0] = byte.MinValue;
            buffer.Append(FuzzInputs.MaximumBytes).Clear();
            if (buffer[0] != byte.MaxValue || buffer[1] != byte.MinValue)
            {
                return false;
            }

            buffer.Clear();
            var empty = buffer.Append(0).IsEmpty;
            bytes.CopyTo(buffer.Append(bytes.Length));
            foreach (var item in bytes)
            {
                buffer.Add(item);
            }

            try
            {
                _ = buffer.Append(-1);
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return empty && buffer.AsSpan()[..bytes.Length].SequenceEqual(bytes) && buffer.AsSpan()[bytes.Length..].SequenceEqual(bytes)
                    && (bytes.Length == 0 || buffer[0] == bytes[0]);
            }
        }
        finally
        {
            buffer.Clear();
        }
    });
}
