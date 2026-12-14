// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks supported TrueType character map formats and the bounds of each subtable layout.</summary>
public sealed class TrueTypeCmapFuzzTests
{
    /// <summary>The header of a cmap with 32-bit groups.</summary>
    private const int GroupHeader = 16;

    /// <summary>The bytes in a mapping group.</summary>
    private const int GroupSize = 12;

    /// <summary>Byte maps, trimmed tables and segmented maps select the glyph at the supplied code.</summary>
    [Test]
    public void ShortFormatsSelectGlyphs() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (seed, gid) =>
    {
        const int bytesStart = 6;
        const int trimmedHeader = 10;
        var map = new byte[bytesStart + byte.MaxValue + 1];
        map[bytesStart + seed] = gid;
        var code = seed + 1;
        byte[] trimmed = [0, 0x06, 0, trimmedHeader + sizeof(ushort), 0, 0, 0, seed, 0, 1, 0, gid];
        var delta = new byte[0x1A];
        Word(delta, 0, 0x04);
        Word(delta, 0x06, sizeof(ushort));
        Word(delta, 0x0E, code);
        Word(delta, 0x12, code);
        Word(delta, 0x14, gid);
        if (!TrueTypeCmap.IsSupported(map, 0) || !TrueTypeCmap.IsSupported(trimmed, 0) || !TrueTypeCmap.IsSupported(delta, 0)
            || TrueTypeCmap.Lookup(map, 0, seed) != gid || TrueTypeCmap.Lookup(map, 0, byte.MaxValue + 1) != 0
            || TrueTypeCmap.Lookup(trimmed, 0, seed) != gid || TrueTypeCmap.Lookup(trimmed, 0, seed - 1) != 0 || TrueTypeCmap.Lookup(trimmed, 0, seed + 1) != 0
            || TrueTypeCmap.Lookup(delta, 0, code) != gid + code || TrueTypeCmap.Lookup(delta, 0, code - 1) != 0
            || TrueTypeCmap.Lookup(delta, 0, code + 1) != 0 || TrueTypeCmap.Lookup(delta, 0, int.MaxValue) != 0)
        {
            return false;
        }

        Word(delta, 0x16, sizeof(ushort));
        if (TrueTypeCmap.Lookup(delta, 0, code) != 0)
        {
            return false;
        }

        Word(delta, 0x18, 1);
        return TrueTypeCmap.Lookup(delta, 0, code) == gid + 1 && TrueTypeCmap.Lookup(map, -1, seed) == 0
            && TrueTypeCmap.Lookup(map, 0, -1) == 0 && !TrueTypeCmap.IsSupported(map, -1) && !TrueTypeCmap.IsSupported([0], 0)
            && !TrueTypeCmap.IsSupported([0, 1], 0) && TrueTypeCmap.Lookup([0, 1], 0, seed) == 0
            && TrueTypeCmap.Lookup([0, 0x07], 0, seed) == 0 && TrueTypeCmap.Lookup([1, seed], 0, seed) == 0;
    });

    /// <summary>Sequential and constant groups differ only in their glyph increment; oversized fields are rejected.</summary>
    [Test]
    public void GroupFormatsFollowDeclaredRanges() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (seed, glyph) =>
    {
        var first = 0x10000 + seed;
        var map = new byte[GroupHeader + GroupSize];
        Word(map, 0, 0x0C);
        Dword(map, GroupHeader - sizeof(uint), 1);
        Dword(map, GroupHeader, (uint)first);
        Dword(map, GroupHeader + sizeof(uint), (uint)first + 1);
        Dword(map, GroupHeader + GroupSize - sizeof(uint), glyph);
        if (!TrueTypeCmap.IsSupported(map, 0) || TrueTypeCmap.Lookup(map, 0, first) != glyph || TrueTypeCmap.Lookup(map, 0, first + 1) != glyph + 1
            || TrueTypeCmap.Lookup(map, 0, first - 1) != 0 || TrueTypeCmap.Lookup(map, 0, first + 1 + 1) != 0)
        {
            return false;
        }

        Word(map, 0, 0x0D);
        var constant = TrueTypeCmap.IsSupported(map, 0) && TrueTypeCmap.Lookup(map, 0, first + 1) == glyph;
        Dword(map, GroupHeader + GroupSize - sizeof(uint), uint.MaxValue);
        var wrongGlyph = Rejects(map, 0, first);
        Dword(map, GroupHeader - sizeof(uint), uint.MaxValue);
        return constant && wrongGlyph && Rejects(map, 0, first) && Rejects(map, map.Length, first);
    });

    /// <summary>Writes a big-endian word at a table offset.</summary>
    /// <param name="bytes">The table.</param>
    /// <param name="offset">The word position.</param>
    /// <param name="value">A sixteen-bit value.</param>
    private static void Word(byte[] bytes, int offset, int value) => BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset), (ushort)value);

    /// <summary>Writes a big-endian double word at a table offset.</summary>
    /// <param name="bytes">The table.</param>
    /// <param name="offset">The field position.</param>
    /// <param name="value">The field value.</param>
    private static void Dword(byte[] bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), value);

    /// <summary>Checks an out-of-bounds group or offset reports the font format error.</summary>
    /// <param name="map">The table.</param>
    /// <param name="offset">The table offset.</param>
    /// <param name="code">The requested character.</param>
    /// <returns>Whether the table was rejected.</returns>
    private static bool Rejects(byte[] map, int offset, int code)
    {
        try
        {
            _ = TrueTypeCmap.Lookup(map, offset, code);
            return false;
        }
        catch (PdfException ex) when (ex.Error == PdfError.Format)
        {
            return true;
        }
    }
}
