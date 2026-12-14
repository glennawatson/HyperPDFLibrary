// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if !NET11_0_OR_GREATER
using CsCheck;
using HyperPdfLibrary.Compat;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks end-of-input reporting in the stream-based .NET 10 decoder.</summary>
public sealed class EndTrackingStreamFuzzTests
{
    /// <summary>Only a nonempty read past the input sets the flag, and detached inputs cannot be read.</summary>
    [Test]
    public void ReadsTrackPositionAndEnd() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte).Sample(static (bytes, count) => CheckReads(bytes, count));

    /// <summary>Neither seeking nor writing is supported, for any requested offset.</summary>
    [Test]
    public void ReadOnlyStreamRejectsEdits() =>
        Gen.Int.Sample(static offset =>
        {
            using var source = new EndTrackingStream();
            return Rejects(() => source.Seek(offset, SeekOrigin.Begin)) && Rejects(() => source.Position = offset)
                && Rejects(() => source.SetLength(offset)) && Rejects(() => source.Write([], 0, 0));
        });

    /// <summary>Reads a prefix, the remaining bytes, then past the end while the input stays pinned.</summary>
    /// <param name="bytes">The input.</param>
    /// <param name="count">The requested prefix length.</param>
    /// <returns>Whether the stream obeyed the read contract.</returns>
    private static unsafe bool CheckReads(byte[] bytes, int count)
    {
        fixed (byte* input = bytes)
        {
            using var source = new EndTrackingStream();
            source.Reset(input, bytes.Length);
            source.Flush();
            var read = Math.Min(bytes.Length, count);
            var actual = new byte[bytes.Length];
            if (!IsAttached(source, bytes.Length) || source.Read(actual, 0, read) != read || source.Position != read)
            {
                return false;
            }

            source.ReadExactly(actual.AsSpan(read));
            if (!actual.AsSpan().SequenceEqual(bytes) || !TracksEnd(source))
            {
                return false;
            }

            source.Release();
            var detached = IsDetached(source);
            source.Reset(input, bytes.Length);
            return detached && IsAttached(source, bytes.Length) && !source.EndReached;
        }
    }

    /// <summary>Checks the capabilities and initial position of an attached stream.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="length">The attached length.</param>
    /// <returns>Whether the stream is ready to read.</returns>
    private static bool IsAttached(EndTrackingStream source, int length) =>
        source.CanRead && !source.CanWrite && !source.CanSeek && source.Length == length && source.Position == 0;

    /// <summary>Checks that the stream holds no input after release.</summary>
    /// <param name="source">The stream.</param>
    /// <returns>Whether the stream has detached.</returns>
    private static bool IsDetached(EndTrackingStream source) => !source.CanRead && source.Position == 0 && source.Length == 0;

    /// <summary>Checks the effect of empty and nonempty reads after all bytes have been read.</summary>
    /// <param name="source">The stream.</param>
    /// <returns>Whether only the nonempty read reported end of input.</returns>
    private static bool TracksEnd(EndTrackingStream source) =>
        source.Read([]) == 0 && !source.EndReached && source.ReadByte() == -1 && source.EndReached;

    /// <summary>Checks that a stream operation is unsupported.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>Whether the stream rejected the operation.</returns>
    private static bool Rejects(Action operation)
    {
        try
        {
            operation();
            return false;
        }
        catch (NotSupportedException)
        {
            return true;
        }
    }
}
#endif
