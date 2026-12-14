// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks standard and Pascal-string glyph names without reading outside the post table.</summary>
public sealed class PostNamesFuzzTests
{
    /// <summary>The first name index of a format two table.</summary>
    private const int Indices = 34;

    /// <summary>Glyph indices select standard names or complete custom names, never bytes belonging to another table.</summary>
    [Test]
    public void NamesStayInTable() => Gen.Byte.Array[1, byte.MaxValue].Sample(static name =>
    {
        const int count = 4;
        const int strings = Indices + (count * sizeof(ushort));
        var table = new byte[strings + name.Length + 1];
        table[1] = 1;
        var range = new TableRange(0, table.Length);
        var standard = PostNames.Read(table, range);
        var glyph = name[0];
        if (!CryptographicOperations.FixedTimeEquals(standard.GetName(table, glyph), CffStandardData.GetMacGlyphName(glyph)) || !standard.GetName(table, -1).IsEmpty)
        {
            return false;
        }

        table[1] = 0x02;
        table[Indices - 1] = count;
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(Indices + sizeof(ushort)), CffStandardData.MacGlyphCount);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(Indices + (sizeof(ushort) * 0x02)), CffStandardData.MacGlyphCount + 1);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(Indices + (sizeof(ushort) * 0x03)), CffStandardData.MacGlyphCount);
        table[strings] = (byte)name.Length;
        name.CopyTo(table, strings + 1);
        var full = PostNames.Read(table, range);
        var shortName = PostNames.Read(table, range with { Length = range.Length - 1 });
        var shortHeader = PostNames.Read(table, new(0, Indices - 1));
        return full.GetName(table, 0).SequenceEqual(".notdef"u8) && full.GetName(table, 1).SequenceEqual(name)
            && full.GetName(table, count - 1).SequenceEqual(name) && full.GetName(table, count - 1 - 1).IsEmpty
            && shortName.GetName(table, 1).IsEmpty && shortHeader.GetName(table, 0).IsEmpty && full.GetName(table, count).IsEmpty;
    });
}
