// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Compat;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks deflate and zlib stream boundaries, output limits and reuse of codec state.</summary>
public sealed class ZLibCodecFuzzTests
{
    /// <summary>The zlib header preceding the deflate blocks.</summary>
    private const int HeaderSize = 2;

    /// <summary>The zlib checksum following the deflate blocks.</summary>
    private const int ChecksumSize = 4;

    /// <summary>Raw and framed streams decode identically across reuse and after the scratch owner closes.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void OwnershipDoesNotChangeOutput(CancellationToken cancellationToken) =>
        Gen.Select(FuzzInputs.Bytes, Gen.Enum<PdfCompressionLevel>(), Gen.Bool).Sample((bytes, level, raw) =>
        {
            var pools = new ScratchPools();
            try
            {
                if (!RoundTrip(bytes, level, raw, pools, cancellationToken) || !RoundTrip(bytes, level, raw, pools, cancellationToken))
                {
                    return false;
                }

                pools.Close();
                return RoundTrip(bytes, level, raw, pools, cancellationToken);
            }
            finally
            {
                pools.Close();
            }
        });

    /// <summary>The windowed check accepts a complete stream at its exact size and rejects missing data or excess output.</summary>
    /// <param name="cancellationToken">Cancels checking and decoding.</param>
    [Test]
    public void WindowedCheckMatchesMessageLength(CancellationToken cancellationToken) =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte[1, byte.MaxValue]).Sample((bytes, windowSize) =>
        {
            var compressed = default(PooledBuffer);
            var output = default(PooledBuffer);
            try
            {
                ZLibCodec.Compress(bytes, ref compressed);
                var encoded = compressed.WrittenSpan;
                var window = new byte[windowSize];
                return ZLibCodec.Check(encoded, bytes.Length, window, cancellationToken) == ZLibCheck.Clean
                    && ZLibCodec.Check(encoded, bytes.Length - 1, window, cancellationToken) == ZLibCheck.TooLong
                    && ZLibCodec.Check(encoded[..^1], bytes.Length, window, cancellationToken) == ZLibCheck.Unsound
                    && !ZLibCodec.Decompress([], false, ref output, cancellationToken)
                    && ZLibCodec.Decompress(encoded, false, ref output, cancellationToken) && output.WrittenSpan.SequenceEqual(bytes);
            }
            finally
            {
                compressed.Dispose();
                output.Dispose();
            }
        });

    /// <summary>A header asking for a preset dictionary, which no PDF stream has, is reported as damage, not thrown.</summary>
    /// <param name="cancellationToken">Cancels checking and decoding.</param>
    [Test]
    public void APresetDictionaryIsDamage(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.Sample(bytes =>
        {
            // 0x78 0x20 is a valid zlib header with the dictionary flag set; the dictionary's checksum follows.
            byte[] input = [0x78, 0x20, 0, 0, 0, 1, .. bytes];
            var output = default(PooledBuffer);
            try
            {
                return !ZLibCodec.Decompress(input, false, ref output, cancellationToken)
                    && output.Length == 0
                    && ZLibCodec.Check(input, byte.MaxValue, new byte[byte.MaxValue], cancellationToken) == ZLibCheck.Unsound;
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>Compressing no data still gives a whole stream, with or without a scratch owner.</summary>
    /// <param name="cancellationToken">Cancels decompression.</param>
    [Test]
    public void EmptyDataCompressesToAWholeStream(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Enum<PdfCompressionLevel>(), Gen.Bool, Gen.Bool).Sample((level, raw, owned) =>
        {
            var pools = owned ? new ScratchPools() : null;
            try
            {
                var encoded = default(PooledBuffer);
                var decoded = default(PooledBuffer);
                try
                {
                    ZLibCodec.Compress([], level, ref encoded, pools);
                    return ZLibCodec.Decompress(Payload(encoded.WrittenSpan, raw), raw, ref decoded, cancellationToken) && decoded.Length == 0;
                }
                finally
                {
                    encoded.Dispose();
                    decoded.Dispose();
                }
            }
            finally
            {
                pools?.Close();
            }
        });

    /// <summary>The operation-local decoder rejects an empty source in both formats.</summary>
    [Test]
    public void EmptySourceIsIncomplete() =>
        Gen.Bool.Sample(static raw =>
        {
            var output = default(PooledBuffer);
            try
            {
                return !ZLibCodec.Decompress([], raw, ref output) && output.Length == 0;
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>Compression method zero is not deflate, regardless of the bytes after the header.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void InvalidHeaderIsNotSound(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.Sample(bytes =>
        {
            byte[] input = [0, 0, .. bytes];
            var output = default(PooledBuffer);
            try
            {
                return !ZLibCodec.Decompress(input, false, ref output, cancellationToken)
                    && ZLibCodec.Check(input, bytes.Length, new byte[1], cancellationToken) == ZLibCheck.Unsound;
            }
            finally
            {
                output.Dispose();
            }
        });

    /// <summary>A full output buffer must not accept a further decompressed byte.</summary>
    /// <param name="cancellationToken">Cancels decompression.</param>
    [Test]
    public void FullOutputRefusesMoreData(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample((value, raw) =>
        {
            var compressed = default(PooledBuffer);
            var output = new PooledBuffer(1) { MaximumLength = 1 };
            try
            {
                output.WriteByte(value);
                byte[] data = [value];
                ZLibCodec.Compress(data, ref compressed);
                var input = Payload(compressed.WrittenSpan, raw);
                _ = ZLibCodec.Decompress(input, raw, ref output, cancellationToken);
                return false;
            }
            catch (PdfException)
            {
                return output.Length == 1 && output.WrittenSpan[0] == value;
            }
            finally
            {
                compressed.Dispose();
                output.Dispose();
            }
        });

    /// <summary>Compresses and decompresses with the same explicit owner.</summary>
    /// <param name="bytes">The expected output.</param>
    /// <param name="level">The compression level.</param>
    /// <param name="raw">Whether to remove the zlib framing before decoding.</param>
    /// <param name="pools">The scratch owner.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <returns>Whether decoding finished and reproduced the input bytes.</returns>
    private static bool RoundTrip(byte[] bytes, PdfCompressionLevel level, bool raw, ScratchPools pools, CancellationToken cancellationToken)
    {
        var encoded = default(PooledBuffer);
        var decoded = new PooledBuffer(bytes.Length);
        try
        {
            ZLibCodec.Compress(bytes, level, ref encoded, pools);
            return ZLibCodec.Decompress(Payload(encoded.WrittenSpan, raw), raw, ref decoded, pools, cancellationToken)
                && bytes.AsSpan().SequenceEqual(decoded.WrittenSpan);
        }
        finally
        {
            encoded.Dispose();
            decoded.Dispose();
        }
    }

    /// <summary>Selects the whole zlib stream or just its deflate blocks.</summary>
    /// <param name="encoded">The zlib stream.</param>
    /// <param name="raw">Whether the decoder expects raw blocks.</param>
    /// <returns>The input for the selected decoder.</returns>
    private static ReadOnlySpan<byte> Payload(ReadOnlySpan<byte> encoded, bool raw) => raw ? encoded[HeaderSize..^ChecksumSize] : encoded;
}
