// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that glyph subsetting writes complete headers and repairs missing references consistently.</summary>
public sealed class TrueTypeRenumbererFuzzTests
{
    /// <summary>A composite component outside the source glyph set becomes glyph zero in the subset.</summary>
    [Test]
    public void MissingComponentUsesNotdef() => Gen.Byte.Sample(static seed =>
    {
        var source = PdfFontSource.OpenOrThrow(TestFont.Create());
        var input = source.Font;
        var glyph = source.GetGlyph('é');
        var glyf = input.Tables.Single(static t => t.Tag == SfntTags.Glyf);
        var wide = BinaryPrimitives.ReadInt16BigEndian(input.Table(SfntTags.Head)[0x32..]) == 1;
        if (!TrueTypeLocations.TryRead(input.Table(SfntTags.Loca), glyf.Length, source.GlyphCount, wide, out var offsets))
        {
            return false;
        }

        var component = new CompositeWalker(input.Table(SfntTags.Glyf)[offsets[glyph]..offsets[glyph + 1]]);
        if (!component.MoveNext())
        {
            return false;
        }

        BinaryPrimitives.WriteUInt16BigEndian(input.Data.AsSpan(glyf.Offset + offsets[glyph] + component.GlyphOffset), (ushort)(source.GlyphCount + seed));
        var subset = TrueTypeRenumberer.Subset(input, source.Facts, [glyph], new());
        if (subset is null || !SfntFont.TryRead(subset.Data, 0, out var output, out _))
        {
            return false;
        }

        var location = BinaryPrimitives.ReadInt32BigEndian(output.Table(SfntTags.Loca)[sizeof(int)..]);
        var rewritten = new CompositeWalker(output.Table(SfntTags.Glyf)[location..]);
        return rewritten.MoveNext() && rewritten.Glyph == 0;
    });

    /// <summary>Required headers and ordered offsets are checked before a new font is written. Missing optional tables stay missing.</summary>
    [Test]
    public void SubsetNeedsCompleteHeaders() => Gen.Byte.Sample(static seed =>
    {
        var source = PdfFontSource.Open(TestFont.Create()).Source!;
        var font = source.Font;
        var facts = source.Facts;
        var state = new PdfFontEmbeddingState();
        if (TrueTypeRenumberer.Subset(font, facts with { GlyphCount = 0 }, [], state) is not null)
        {
            return false;
        }

        foreach (var tag in new[] { SfntTags.Head, SfntTags.Maxp, SfntTags.Hhea })
        {
            var missing = font with { Tables = [.. font.Tables.Where(table => table.Tag != tag)] };
            if (TrueTypeRenumberer.Subset(missing, facts, [], state) is not null)
            {
                return false;
            }
        }

        var index = 1 + (seed % (facts.GlyphCount - 1));
        var noPost = font with { Tables = [.. font.Tables.Where(static table => table.Tag != SfntTags.Post)] };
        var subset = TrueTypeRenumberer.Subset(noPost, facts, [-1, 0, index, index, facts.GlyphCount], state);
        if (subset is null || subset.Original[0] != 0 || subset.Original[1] != index || !SfntFont.TryRead(subset.Data, 0, out var result, out _) || result.Has(SfntTags.Post))
        {
            return false;
        }

        var damaged = font with { Data = (byte[])font.Data.Clone() };
        var loca = damaged.Data.AsSpan(damaged.Tables.Single(static t => t.Tag == SfntTags.Loca).Offset);
        var wide = BinaryPrimitives.ReadInt16BigEndian(font.Table(SfntTags.Head)[0x32..]) == 1;
        if (wide)
        {
            BinaryPrimitives.WriteInt32BigEndian(loca, sizeof(ushort));
            BinaryPrimitives.WriteInt32BigEndian(loca[sizeof(int)..], 0);
        }
        else
        {
            BinaryPrimitives.WriteInt16BigEndian(loca, 1);
            BinaryPrimitives.WriteInt16BigEndian(loca[sizeof(short)..], 0);
        }

        return TrueTypeRenumberer.Subset(damaged, facts, [index], state) is null;
    });
}
