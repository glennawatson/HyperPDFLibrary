// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks private dictionaries, sparse subroutines and the different containers for a Type 1 font.</summary>
public sealed class Type1ParserFuzzTests
{
    /// <summary>Stopping at the next dictionary must not consume its name, even when several declared subroutines are absent.</summary>
    [Test]
    public void SparseSubrsLeaveCharStringsAvailable() => Gen.Byte.Sample(static code =>
    {
        var header = Encoding.ASCII.GetBytes($"/Encoding 256 array dup {code} /A put def");
        foreach (var count in new[] { 1, 1 + sizeof(short) })
        {
            var secret = Encoding.ASCII.GetBytes($"/lenIV -1 /Subrs {count} array dup 0 1 RD X /CharStrings 1 dict /A 1 RD Y end");
            if (!Type1Parser.TryReadParts(header, secret, out var parts) || !parts.CharData.AsSpan().SequenceEqual("XY"u8)
                || parts.EncodingEntries is not [var entry] || entry.Code != code || parts.Subrs.Length != count || parts.Glyphs is not [var glyph]
                || glyph.Offset != 1 || glyph.Length != 1)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Ignored encoding and subroutine tokens cannot replace a subsequent valid glyph entry.</summary>
    [Test]
    public void InvalidEntriesLeaveFollowingNamesIntact() => Gen.Byte.Sample(static code =>
    {
        var clear = Encoding.ASCII.GetBytes($"/FontMatrix [1 0] /FontBBox {{0 1}} /Encoding 256 array dup word dup 1.5 dup -1 dup 1 word dup {code} /A put def");
        foreach (var length in new[] { string.Empty, "/lenIV unknown", "/lenIV 1.5", "/lenIV -1" })
        {
            var secret = Encoding.ASCII.GetBytes($"{length} /Subrs 2 array dup word dup 1.5 dup 0 word dup -1 0 RD X dup 0 1.5 RD /CharStrings dict begin /ignored name /bad 1.5 RD /A 1 RD Y end");
            if (!Type1Parser.TryReadParts(clear, secret, out var parts) || parts.Glyphs.Length != 1 || parts.EncodingEntries is not [var item] || item.Code != code
                || !parts.Names.AsSpan(parts.GlyphNames[0].Offset, parts.GlyphNames[0].Length).SequenceEqual("A"u8))
            {
                return false;
            }
        }

        return !Type1Parser.TryReadParts(clear, [], out _) && !Type1Parser.TryReadParts(clear, "/CharStrings 0 dict end"u8, out _)
            && !Type1Parser.TryReadParts(clear, "/CharStrings 1 dict end /Subrs 1 array"u8, out _)
            && FuzzInputs.RejectsFormat(() => Type1Parser.TryReadParts(clear, "/CharStrings 1 /A -1 RD"u8, out _))
            && FuzzInputs.RejectsFormat(() => Type1Parser.TryReadParts(clear, "/CharStrings 1 /A 4 RD"u8, out _))
            && FuzzInputs.RejectsFormat(() => Type1Parser.TryReadParts(clear, "/CharStrings 1 /A 4 RD S"u8, out _));
    });

    /// <summary>PFB segments, hexadecimal PFA and binary eexec carry identical decrypted outlines.</summary>
    [Test]
    public void ContainersPreserveGlyphPrograms() => Gen.Byte.Sample(static seed =>
    {
        var raw = TestFontPrograms.Type1(out var split);
        var ascii = raw[..split];
        var binary = raw[split..];
        var middle = Math.Min(binary.Length, seed);
        byte[] pfb = [.. Segment(1, ascii), .. Segment(0x02, binary[..middle]), .. Segment(0x02, binary[middle..]), .. Segment(0x03, [])];
        byte[] hex = [.. ascii, .. Encoding.ASCII.GetBytes(Convert.ToHexString(binary))];
        if (!Type1Parser.TryParse(raw, split, out var rawParts) || !Type1Parser.TryParse(pfb, 0, out var pfbParts) || !Type1Parser.TryParse(hex, 0, out var hexParts)
            || !rawParts.CharData.SequenceEqual(hexParts.CharData) || !rawParts.CharData.SequenceEqual(pfbParts.CharData))
        {
            return false;
        }

        return !Type1Parser.TryParse("eexec   "u8, 0, out _) && !Type1Parser.TryParse(Segment(1, ascii), 0, out _)
            && FuzzInputs.RejectsFormat(() => Type1Parser.TryParse(Segment(1, ascii).AsSpan(0, ascii.Length), 0, out _));
    });

    /// <summary>Encodes one PFB segment with its byte count in little-endian order.</summary>
    /// <param name="type">The segment type.</param>
    /// <param name="content">The segment bytes.</param>
    /// <returns>The whole segment.</returns>
    private static byte[] Segment(byte type, byte[] content)
    {
        byte[] segment = [0x80, type, 0, 0, 0, 0, .. content];
        BinaryPrimitives.WriteInt32LittleEndian(segment.AsSpan(sizeof(short)), content.Length);
        return segment;
    }
}
