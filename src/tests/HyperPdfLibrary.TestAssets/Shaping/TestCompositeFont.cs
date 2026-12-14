// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace HyperPdfLibrary.TestAssets.Shaping;

/// <summary>Builds a font with a box at glyph zero and a caller-supplied composite at glyph one.</summary>
public static class TestCompositeFont
{
    /// <summary>The right edge of the box, in font units.</summary>
    public static readonly int Right = 128;

    /// <summary>The top of the box, in font units.</summary>
    public static readonly int Top = 64;

    /// <summary>The left edge of the box written by the shared table builder.</summary>
    public static readonly int Left = 40;

    /// <summary>Creates the font with either short or long glyph offsets.</summary>
    /// <param name="composite">The complete composite glyph record.</param>
    /// <param name="longOffsets">Whether to use four-byte glyph offsets.</param>
    /// <param name="cmap">The optional character map.</param>
    /// <returns>The sfnt bytes.</returns>
    public static byte[] Create(byte[] composite, bool longOffsets, byte[]? cmap)
    {
        const int glyphs = 2;
        const int locaFormat = 0x32;
        var box = SfntTables.Box(Right, Top);
        var end = box.Length + composite.Length;
        var glyf = new byte[end + (end & 1)];
        box.CopyTo(glyf, 0);
        composite.CopyTo(glyf, box.Length);
        var head = SfntTables.Head();
        var loca = new byte[(glyphs + 1) * (longOffsets ? sizeof(uint) : sizeof(ushort))];
        if (longOffsets)
        {
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(sizeof(uint)), (uint)box.Length);
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(glyphs * sizeof(uint)), (uint)glyf.Length);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(locaFormat), 0);
            BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(sizeof(ushort)), (ushort)(box.Length / sizeof(ushort)));
            BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(glyphs * sizeof(ushort)), (ushort)(glyf.Length / sizeof(ushort)));
        }

        return SfntTables.Assemble(new()
        {
            [SfntTables.Tag("head")] = head,
            [SfntTables.Tag("glyf")] = glyf,
            [SfntTables.Tag("loca")] = loca,
            [SfntTables.Tag("maxp")] = SfntTables.Maxp(glyphs),
            [SfntTables.Tag("cmap")] = cmap ?? [],
        });
    }
}
