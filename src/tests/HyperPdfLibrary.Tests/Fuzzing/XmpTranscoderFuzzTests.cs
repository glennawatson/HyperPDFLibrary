// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks byte order, scalar validation and byte order marks against the strict .NET text encodings.</summary>
public sealed class XmpTranscoderFuzzTests
{
    /// <summary>The UTF-8 decoder rejects invalid bytes rather than writing replacement characters.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Wide conversion accepts exactly what the strict Unicode decoder accepts.</summary>
    [Test]
    public void ConversionAgreesWithStrictUnicode() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (bytes, big, wide, marked) =>
        {
            Encoding encoding = wide ? new UTF32Encoding(big, marked, true) : new UnicodeEncoding(big, marked, true);
            var format = Format(big, wide);
            var mark = encoding.GetPreamble();
            var toUtf8 = XmpTranscoder.ToUtf8(bytes, format);
            var fromUtf8 = XmpTranscoder.FromUtf8(bytes, format, mark);
            return Same(toUtf8, Convert(encoding, StrictUtf8, bytes, [])) && Same(fromUtf8, Convert(StrictUtf8, encoding, bytes, mark));
        });

    /// <summary>Packets with non-BMP scalars retain their bytes on a round trip, with or without a leading mark.</summary>
    [Test]
    public void DetectionAndRoundTripPreserveWidePackets() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.UShort).Sample(static (big, wide, marked, offset) =>
        {
            const int nonBmp = 0x10000;
            Encoding encoding = wide ? new UTF32Encoding(big, marked, true) : new UnicodeEncoding(big, marked, true);
            var value = $"<x>{new Rune(nonBmp + offset)}</x>";
            var mark = encoding.GetPreamble();
            byte[] raw = [.. mark, .. encoding.GetBytes(value)];
            var format = XmpTranscoder.Detect(raw, out var length);
            return format == Format(big, wide) && mark.Length == length
                && Same(XmpTranscoder.ToUtf8(raw.AsSpan(length), format), StrictUtf8.GetBytes(value))
                && Same(XmpTranscoder.FromUtf8(StrictUtf8.GetBytes(value), format, mark), raw)
                && XmpTranscoder.Detect([], out var empty) == XmpEncoding.Utf8 && empty == 0
                && XmpTranscoder.Detect("<p"u8, out var narrow) == XmpEncoding.Utf8 && narrow == 0;
        });

    /// <summary>Gets the wide packet format for a width and byte order.</summary>
    /// <param name="big">Whether the high byte is first.</param>
    /// <param name="wide">Whether the units are four bytes wide.</param>
    /// <returns>The corresponding XMP format.</returns>
    private static XmpEncoding Format(bool big, bool wide)
    {
        if (wide)
        {
            return big ? XmpEncoding.Utf32BigEndian : XmpEncoding.Utf32LittleEndian;
        }

        return big ? XmpEncoding.Utf16BigEndian : XmpEncoding.Utf16LittleEndian;
    }

    /// <summary>Converts bytes with an independent strict decoder and encoder.</summary>
    /// <param name="source">The source encoding.</param>
    /// <param name="target">The target encoding.</param>
    /// <param name="bytes">The encoded content.</param>
    /// <param name="mark">The output prefix.</param>
    /// <returns>The resulting bytes or null for an invalid sequence.</returns>
    private static byte[]? Convert(Encoding source, Encoding target, byte[] bytes, byte[] mark)
    {
        try
        {
            return [.. mark, .. target.GetBytes(source.GetString(bytes))];
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>Checks that refusal is not confused with encoding an empty string.</summary>
    /// <param name="actual">The actual bytes.</param>
    /// <param name="expected">The expected bytes.</param>
    /// <returns>Whether the two conversions agree.</returns>
    private static bool Same(byte[]? actual, byte[]? expected) =>
        actual is null ? expected is null : expected is not null && actual.AsSpan().SequenceEqual(expected);
}
