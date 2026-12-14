// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks byte, trimmed and segmented TrueType character maps without loading an entire font.</summary>
public sealed class PdfATrueTypeCmapReaderFuzzTests
{
    /// <summary>The byte offset of the first subtable in a one-record cmap.</summary>
    private const ushort Subtable = 12;

    /// <summary>The segment and trimmed array formats.</summary>
    private const ushort Segment = 4;

    /// <summary>The format of a trimmed array.</summary>
    private const ushort Trimmed = 6;

    /// <summary>The full format-zero code space.</summary>
    private const int ByteCodes = byte.MaxValue + 1;

    /// <summary>Byte maps contain every code including zero, while format six maps only the declared interval.</summary>
    [Test]
    public void ArrayFormatsPreserveTheirCodeInterval() =>
        Gen.Select(Gen.Byte, Gen.UShort, Gen.UShort).Sample(static (code, glyph, platform) =>
        {
            byte[] bytes = [.. Words(0, 1, platform, 1, 0, Subtable, 0, 0, 0), .. new byte[ByteCodes]];
            bytes[bytes.Length - ByteCodes + code] = (byte)glyph;
            var full = PdfATrueTypeCmapReader.Read(new(bytes), 0)[0];
            var trimmed = PdfATrueTypeCmapReader.Read(new(Words(0, 1, platform, 0, 0, Subtable, Trimmed, 0, 0, code, 1, glyph)), 0)[0];
            return full.Map.Count == ByteCodes && full.SampleCode == 0 && full.PlatformId == platform && full.Glyph(code) == (byte)glyph
                && trimmed.Map.Count == 1 && trimmed.SampleCode == code && trimmed.Glyph(code) == glyph && trimmed.Glyph(code + 1) == 0;
        });

    /// <summary>Zero range offsets add the delta to the character code; explicit glyph zero never takes the delta.</summary>
    [Test]
    public void SegmentOffsetsChooseTheSourceOfTheGlyph() =>
        Gen.Select(Gen.UShort, Gen.UShort, Gen.Byte, Gen.Bool).Sample(static (delta, glyph, code, indexed) =>
        {
            var offset = indexed ? (ushort)sizeof(ushort) : (ushort)0;
            var map = SegmentMap(code, code, delta, offset, glyph);
            var expected = indexed ? glyph : code;
            return SegmentMap(code, code, delta, sizeof(ushort), 0).Glyph(code) == 0 && map.Glyph(code) == (indexed && glyph == 0 ? 0 : unchecked((ushort)(expected + delta)))
                && map.Glyph(code + 1) == 0 && map.SampleCode == code;
        });

    /// <summary>Indexed sentinel segments, reversed intervals and unsupported formats leave an empty mapping.</summary>
    [Test]
    public void EmptySegmentsAndUnknownFormatsHaveNoSample() =>
        Gen.Byte.Sample(static first =>
        {
            var empty = SegmentMap((ushort)(first + 1), first, first, 0, first);
            var reversed = SegmentMap((ushort)(first + 1), first, first, sizeof(ushort), first);
            var sentinel = SegmentMap(ushort.MaxValue, ushort.MaxValue, first, sizeof(ushort), first);
            var ending = SegmentMap(first, ushort.MaxValue, first, sizeof(ushort), first);
            var unknown = PdfATrueTypeCmapReader.Read(new(Words(0, 1, 0, 0, 0, Subtable, ushort.MaxValue)), 0)[0];
            return empty.SampleCode == -1 && reversed.SampleCode == -1 && sentinel.SampleCode == -1 && ending.SampleCode == -1 && unknown.SampleCode == -1;
        });

    /// <summary>Reads one format-four segment with one glyph-array entry.</summary>
    /// <param name="first">The initial code.</param>
    /// <param name="last">The final code.</param>
    /// <param name="delta">The glyph delta.</param>
    /// <param name="offset">The range offset.</param>
    /// <param name="glyph">The glyph entry.</param>
    /// <returns>The parsed map.</returns>
    private static PdfATrueTypeCmap SegmentMap(ushort first, ushort last, ushort delta, ushort offset, ushort glyph) =>
        PdfATrueTypeCmapReader.Read(new(Words(0, 1, 0, 0, 0, Subtable, Segment, 0, 0, sizeof(ushort), 0, 0, 0, last, 0, first, delta, offset, glyph)), 0)[0];

    /// <summary>Writes consecutive big-endian words in font byte order.</summary>
    /// <param name="words">The unsigned table fields.</param>
    /// <returns>The encoded bytes.</returns>
    private static byte[] Words(params ReadOnlySpan<ushort> words)
    {
        var bytes = new byte[words.Length * sizeof(ushort)];
        for (var i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * sizeof(ushort)), words[i]);
        }

        return bytes;
    }
}
