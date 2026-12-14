// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks OpenType descriptor facts against the bytes of each contributing table.</summary>
public sealed class FontFactsReaderFuzzTests
{
    /// <summary>The smallest usable header.</summary>
    private const int HeadSize = 54;

    /// <summary>The offset of the font units per em.</summary>
    private const int UnitsOffset = 18;

    /// <summary>Both bytes of the glyph count and a full header with usable units are required.</summary>
    [Test]
    public void RequiredTablesMustBeComplete() => Gen.Byte.Sample(static seed =>
    {
        var head = new byte[HeadSize];
        var maxp = new byte[0x06];
        const int regular = 400;
        const int bold = 700;
        head[0x2D] = (byte)(seed & 1);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(sizeof(uint)), seed);
        foreach (var units in new ushort[] { 1, 0x10, 0x4000, 0x4001 })
        {
            BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(UnitsOffset), units);
            var font = Face([new(SfntTags.Head, head), new(SfntTags.Maxp, maxp)]);
            var valid = units is >= 0x10 and <= 0x4000;
            if (FontFactsReader.TryRead(font, out var facts, out var refusal) != valid || valid != (refusal is null)
                || (valid && (facts?.GlyphCount != seed || facts.WeightClass != (head[0x2D] == 0 ? regular : bold))))
            {
                return false;
            }
        }

        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(UnitsOffset), 0x400);
        return !FontFactsReader.TryRead(Face([new(SfntTags.Head, head), new(SfntTags.Maxp, maxp.AsMemory(0, maxp.Length - 1))]), out _, out _)
            && !FontFactsReader.TryRead(Face([new(SfntTags.Head, head.AsMemory(0, HeadSize - 1)), new(SfntTags.Maxp, maxp)]), out _, out _);
    });

    /// <summary>Only complete Unicode or Windows Unicode encoding records count as a Unicode map.</summary>
    [Test]
    public void UnicodeRequiresACompleteRecord() => Gen.Byte.Sample(static seed =>
    {
        var head = new byte[HeadSize];
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(UnitsOffset), 0x400);
        var cmap = new byte[0x0C];
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(sizeof(ushort)), (ushort)(1 + seed));
        foreach (var platform in new ushort[] { 0, 1, 0x03 })
        {
            foreach (var encoding in new ushort[] { 0, 1, 0x0A })
            {
                BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(sizeof(uint)), platform);
                BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(0x06), encoding);
                foreach (var length in new[] { cmap.Length - 1, cmap.Length })
                {
                    var font = Face([new(SfntTags.Head, head), new(SfntTags.Maxp, new byte[0x06]), new(SfntTags.Cmap, cmap.AsMemory(0, length))]);
                    var expected = length == cmap.Length && (platform == 0 || (platform == 0x03 && encoding is 1 or 0x0A));
                    if (!FontFactsReader.TryRead(font, out var facts, out _) || expected != ((facts.Style & FaceStyleFlags.UnicodeCmap) != 0))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    });

    /// <summary>OpenType typographic metrics take priority only when requested and nonzero; Windows metrics are the final fallback.</summary>
    [Test]
    public void MetricsRespectTablePriority() => Gen.Byte.Sample(static seed =>
    {
        var metric = (short)(1 + seed);
        var head = new byte[HeadSize];
        var hhea = new byte[0x24];
        var os2 = new byte[0x5A];
        var post = new byte[0x10];
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(UnitsOffset), 0x400);
        BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(0x4A), metric);
        BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(0x4C), metric);
        foreach (var mode in Enumerable.Range(0, 0x10))
        {
            var useTypo = (mode & 1) != 0;
            var hasTypo = (mode & 0x02) != 0;
            var hasHeader = (mode & 0x04) != 0;
            var cap = (mode & 0x08) != 0;
            var typo = (short)(hasTypo ? metric + 1 : 0);
            var header = (short)(hasHeader ? metric + sizeof(short) : 0);
            BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(sizeof(uint)), header);
            BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(0x06), (short)-header);
            BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(0x3E), useTypo ? (short)0xA1 : (short)0);
            BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(0x44), typo);
            BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(0x46), (short)-typo);
            BinaryPrimitives.WriteInt16BigEndian(os2, cap ? (short)0x02 : (short)1);
            BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(0x58), metric);
            head[0x2D] = hasHeader ? (byte)0x03 : (byte)0;
            os2[0x1E] = cap ? (byte)0x07 : (byte)0x08;
            post[^1] = cap ? (byte)1 : (byte)0;
            var font = Face([new(SfntTags.Head, head), new(SfntTags.Maxp, new byte[0x06]), new(SfntTags.Hhea, hhea), new(SfntTags.Os2, os2), new(SfntTags.Post, post)]);
            var expected = new[] { useTypo ? typo : 0, header, typo, metric }.First(static value => value != 0);
            var expectedStyle = cap ? FaceStyleFlags.Serif | FaceStyleFlags.FixedPitch : FaceStyleFlags.None;
            expectedStyle |= useTypo || hasHeader ? FaceStyleFlags.Bold | FaceStyleFlags.Italic : FaceStyleFlags.None;
            if (!FontFactsReader.TryRead(font, out var facts, out _) || facts.Ascent != expected || facts.Descent != -expected || facts.CapHeight != (cap ? metric : expected)
                || facts.Style != expectedStyle)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Places the given tables next to one another in a single face.</summary>
    /// <param name="entries">The table tags and contents.</param>
    /// <returns>The face pointing to the contents.</returns>
    private static SfntFont Face(SfntEntry[] entries)
    {
        var bytes = new byte[entries.Sum(static entry => entry.Content.Length)];
        var tables = new SfntTable[entries.Length];
        var offset = 0;
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = entries[index];
            entry.Content.Span.CopyTo(bytes.AsSpan(offset));
            tables[index] = new(entry.Tag, offset, entry.Content.Length);
            offset += entry.Content.Length;
        }

        return new(bytes, SfntTags.VersionOne, tables, 0, 1);
    }
}
