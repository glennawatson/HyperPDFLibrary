// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the default vertical origin when a glyph or its outline locations cannot be used.</summary>
public sealed class VerticalMetricsFuzzTests
{
    /// <summary>Unknown glyphs use ascent, as do glyphs in an unordered location table, without losing the declared advance.</summary>
    [Test]
    public void UnavailableGlyphTopsUseAscent() => Gen.Byte.Sample(static seed =>
    {
        const int units = 1000;
        var bytes = TestFont.CreateVertical();
        var source = PdfFontSource.OpenOrThrow(bytes);
        var expected = MathF.Round(source.Facts.Ascent * ((float)units / source.UnitsPerEm));
        var missing = VerticalMetrics.Create(source, [-1, source.GlyphCount + seed]);
        if (!missing.OriginsY.SequenceEqual(new[] { expected, expected }))
        {
            return false;
        }

        var loca = source.Font.Tables.Single(static table => table.Tag == SfntTags.Loca);
        var location = bytes.AsSpan(loca.Offset, loca.Length);
        var wide = BinaryPrimitives.ReadInt16BigEndian(source.Font.Table(SfntTags.Head)[0x32..]) == 1;
        if (wide)
        {
            BinaryPrimitives.WriteInt32BigEndian(location, sizeof(ushort));
            BinaryPrimitives.WriteInt32BigEndian(location[sizeof(int)..], 0);
        }
        else
        {
            BinaryPrimitives.WriteInt16BigEndian(location, 1);
            BinaryPrimitives.WriteInt16BigEndian(location[sizeof(short)..], 0);
        }

        var glyph = seed % source.GlyphCount;
        var damaged = PdfFontSource.OpenOrThrow(bytes);
        var metrics = VerticalMetrics.Create(damaged, [glyph]);
        return metrics.OriginsY is [var origin] && FuzzInputs.Near(origin, expected) && metrics.Advances is [var advance]
            && FuzzInputs.Near(advance, -MathF.Round(damaged.GetAdvanceAlong(glyph, PdfWritingMode.Vertical)));
    });
}
