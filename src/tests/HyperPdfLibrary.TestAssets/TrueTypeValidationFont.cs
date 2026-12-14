// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.TestAssets;

/// <summary>Builds a small font directory with chosen metric, name and optional header tables.</summary>
public static class TrueTypeValidationFont
{
    /// <summary>Builds the directory without requiring a shaping or rendering font.</summary>
    /// <param name="advances">The long horizontal metrics.</param>
    /// <param name="glyphs">The declared glyph count, or null to omit maxp.</param>
    /// <param name="post">The optional PostScript name table.</param>
    /// <param name="missing">A metric table to omit, or null.</param>
    /// <returns>The TrueType font bytes.</returns>
    public static byte[] Create(ushort[] advances, int? glyphs, byte[]? post, string? missing)
    {
        var metrics = new byte[advances.Length * sizeof(uint)];
        for (var i = 0; i < advances.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(metrics.AsSpan(i * sizeof(uint)), advances[i]);
        }

        var tables = new SortedDictionary<uint, byte[]> { [SfntTables.Tag("hhea")] = SfntTables.Hhea(advances.Length), [SfntTables.Tag("hmtx")] = metrics };
        if (glyphs.HasValue)
        {
            tables.Add(SfntTables.Tag("maxp"), SfntTables.Maxp(glyphs.Value));
            tables.Add(SfntTables.Tag("head"), SfntTables.Head());
        }

        if (post is not null)
        {
            tables.Add(SfntTables.Tag("post"), post);
        }

        if (missing is not null)
        {
            _ = tables.Remove(SfntTables.Tag(missing));
        }

        return SfntTables.Assemble(tables);
    }
}
