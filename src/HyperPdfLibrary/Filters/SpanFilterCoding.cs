// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Compression;

namespace HyperPdfLibrary.Filters;

/// <summary>
/// Runs the HyperCodecs ASCIIHexDecode, ASCII85Decode and RunLengthDecode codecs against a <see cref="PooledBuffer"/>. Decoding
/// keeps the buffer's size bound: data that decodes past it keeps the part that fits, then throws the bound's error.
/// </summary>
internal static class SpanFilterCoding
{
    /// <summary>Encodes bytes as ASCII85 text ending with '~&gt;'.</summary>
    /// <param name="input">The bytes.</param>
    /// <param name="output">Receives the text.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    internal static void EncodeAscii85(ReadOnlySpan<byte> input, ref PooledBuffer output, CancellationToken cancellationToken)
    {
        var capacity = PdfAscii85.GetMaximumEncodedLength(input.Length);
        output.Advance(PdfAscii85.Encode(input, output.GetSpan(capacity)[..capacity], cancellationToken));
    }

    /// <summary>Encodes bytes as hexadecimal text ending with '&gt;'.</summary>
    /// <param name="input">The bytes.</param>
    /// <param name="output">Receives the text.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    internal static void EncodeAsciiHex(ReadOnlySpan<byte> input, ref PooledBuffer output, CancellationToken cancellationToken)
    {
        var capacity = PdfAsciiHex.GetMaximumEncodedLength(input.Length);
        output.Advance(PdfAsciiHex.Encode(input, output.GetSpan(capacity)[..capacity], cancellationToken));
    }

    /// <summary>Encodes bytes as runs ending with the length byte 128.</summary>
    /// <param name="input">The bytes.</param>
    /// <param name="output">Receives the runs.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    internal static void EncodeRunLength(ReadOnlySpan<byte> input, ref PooledBuffer output, CancellationToken cancellationToken)
    {
        var capacity = PdfRunLength.GetMaximumEncodedLength(input.Length);
        output.Advance(PdfRunLength.Encode(input, output.GetSpan(capacity)[..capacity], cancellationToken));
    }

    /// <summary>Decodes ASCII85 text. Damaged text keeps whatever decoded.</summary>
    /// <param name="input">The encoded text.</param>
    /// <param name="output">Receives the decoded bytes.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    /// <returns><see langword="false"/> when the text broke ISO 32000-2 7.4.3.</returns>
    internal static bool DecodeAscii85(ReadOnlySpan<byte> input, ref PooledBuffer output, CancellationToken cancellationToken)
    {
        var result = PdfAscii85.DecodePrefix(input, Room(ref output, PdfAscii85.GetMaximumDecodedLength(input)), out var truncated, cancellationToken);
        Finish(ref output, result.Written, truncated);
        return result.Conforming;
    }

    /// <summary>Decodes hexadecimal text. Characters other than digits and white space are skipped.</summary>
    /// <param name="input">The encoded text.</param>
    /// <param name="output">Receives the decoded bytes.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    /// <returns><see langword="false"/> when the text broke ISO 32000-2 7.4.2.</returns>
    internal static bool DecodeAsciiHex(ReadOnlySpan<byte> input, ref PooledBuffer output, CancellationToken cancellationToken)
    {
        var result = PdfAsciiHex.DecodePrefix(input, Room(ref output, PdfAsciiHex.GetMaximumDecodedLength(input.Length)), out var truncated, cancellationToken);
        Finish(ref output, result.Written, truncated);
        return result.Conforming;
    }

    /// <summary>Decodes literal and repeat runs up to the end marker.</summary>
    /// <param name="input">The runs.</param>
    /// <param name="output">Receives the decoded bytes.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    internal static void DecodeRunLength(ReadOnlySpan<byte> input, ref PooledBuffer output, CancellationToken cancellationToken)
    {
        var needed = DecodedLength(input, PdfRunLength.GetDecodedLength, cancellationToken);
        var written = PdfRunLength.DecodePrefix(input, Room(ref output, needed), out var truncated, cancellationToken);
        Finish(ref output, written, truncated);
    }

    /// <summary>Measures a decoded size, saturating when the codec reports that it cannot fit an array.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="measure">The codec's exact-length operation.</param>
    /// <param name="cancellationToken">Cancels measurement.</param>
    /// <returns>The exact size, or the largest integer if it cannot be represented.</returns>
    internal static int DecodedLength(ReadOnlySpan<byte> input, Func<ReadOnlySpan<byte>, CancellationToken, int> measure, CancellationToken cancellationToken)
    {
        try
        {
            return measure(input, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return int.MaxValue;
        }
    }

    /// <summary>Gets the space a decoder may write: what it needs, cut to the room the output bound leaves.</summary>
    /// <param name="output">The buffer.</param>
    /// <param name="needed">The decoder's bound on its output.</param>
    /// <returns>The free space after the written bytes; empty when there is none to give.</returns>
    private static Span<byte> Room(ref PooledBuffer output, int needed)
    {
        var length = Math.Min(needed, output.MaximumLength - output.Length);
        return length > 0 ? output.GetSpan(length)[..length] : [];
    }

    /// <summary>Records the decoded bytes and reports the size bound when more would have followed.</summary>
    /// <param name="output">The buffer.</param>
    /// <param name="written">The bytes the decoder wrote.</param>
    /// <param name="truncated">Whether the decoder stopped at the end of its space.</param>
    private static void Finish(ref PooledBuffer output, int written, bool truncated)
    {
        output.Advance(written);
        if (truncated)
        {
            output.ThrowSizeLimit();
        }
    }
}
