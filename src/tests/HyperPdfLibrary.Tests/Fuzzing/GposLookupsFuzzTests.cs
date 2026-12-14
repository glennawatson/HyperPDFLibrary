// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks OpenType coordinate and advance adjustments in generated positioning tables.</summary>
public sealed class GposLookupsFuzzTests
{
    /// <summary>Single adjustment format two selects the value record corresponding to the covered glyph's index.</summary>
    [Test]
    public void SingleAdjustmentSelectsIndexedValue() => Gen.Byte.Sample(static seed =>
    {
        var glyph = seed + 1;
        var data = OtCoverageFuzzTests.Words(sizeof(ushort), 0x0C, sizeof(uint), sizeof(ushort), 1, seed, 1, sizeof(ushort), glyph, glyph + 1);
        using var buffer = new GlyphBuffer(1);
        buffer.Add(new(glyph + 1, 0, 'b'));
        buffer.BeginPositions();
        var run = new LayoutEngine(new(data), new(default), buffer, true, false);
        return !GposLookups.Apply(run, byte.MaxValue, 1, 0, out _) && GposLookups.Apply(run, 1, 1, 0, out var next)
            && next == 1 && buffer.Positions[0].XAdvance == seed;
    });

    /// <summary>Incomplete pair sets and out-of-range class numbers leave the pen and both glyphs in place.</summary>
    [Test]
    public void MissingPairRecordsDoNotAdjust() => Gen.Byte.Sample(static seed =>
    {
        var a = seed + 1;
        var b = a + 1;
        using var buffer = new GlyphBuffer(sizeof(ushort));
        buffer.Add(new(a, 0, 'a'));
        buffer.Add(new(b, 1, 'b'));
        buffer.BeginPositions();
        var list = GposSubtables.PairGlyphs(a, new PairRule(b, ValueAdjustment.Advance(seed), default));
        BinaryPrimitives.WriteUInt16BigEndian(list.AsSpan(0x08), 0);
        var above = new Dictionary<int, int> { [a] = 1, [b] = 1 };
        var zero = new Dictionary<int, int> { [a] = 0, [b] = 0 };
        foreach (var table in new[] { list, GposSubtables.PairClasses([a], above, zero, [[default]]), GposSubtables.PairClasses([a], zero, above, [[default]]) })
        {
            var run = new LayoutEngine(new(table), new(default), buffer, true, false);
            if (GposLookups.Apply(run, sizeof(ushort), 0, 0, out var next) || next != 1 || buffer.Positions[0].XAdvance != 0 || buffer.Positions[1].XAdvance != 0)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Cursive joining needs both covered glyphs, both records and an exit and entry anchor.</summary>
    [Test]
    public void CursivePairsNeedBothAnchors() => Gen.Byte.Sample(static seed =>
    {
        var a = seed + 1;
        var b = a + 1;
        var anchor = new Anchor(seed, -seed);
        using var buffer = new GlyphBuffer(sizeof(ushort));
        buffer.Add(new(a, 0, 'a'));
        buffer.Add(new(b, 1, 'b'));
        buffer.BeginPositions();
        var cases = new Dictionary<int, Anchor?[]>[]
        {
            new() { [b] = [anchor, anchor] },
            new() { [a] = [anchor, anchor] },
            new() { [a] = [anchor, null], [b] = [anchor, anchor] },
            new() { [a] = [anchor, anchor], [b] = [null, anchor] },
            new() { [a] = [anchor, anchor], [b] = [anchor, anchor] },
        };
        foreach (var entries in cases)
        {
            var table = GposSubtables.Cursive(entries);
            foreach (var count in new[] { 0, 1, entries.Count })
            {
                BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(sizeof(uint)), (ushort)count);
                var run = new LayoutEngine(new(table), new(default), buffer, true, false);
                var expected = count == sizeof(ushort) && entries[a][1].HasValue && entries[b][0].HasValue;
                if (GposLookups.Apply(run, 0x03, 0, 1, out _) != expected)
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Adjustments in a pair compose with single-glyph placements. Unmatched pairs receive only the single adjustment.</summary>
    [Test]
    public void SingleAndPairValuesAccumulate() => Gen.Select(Gen.SByte, Gen.SByte, Gen.Bool).Sample(static (x, y, classes) =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("abxyz");
        var a = fixture.Id('a');
        var b = fixture.Id('b');
        var single = fixture.Gpos.AddLookup(1, 0, GposSubtables.Single([a], new(x, y, x)));
        var pair = classes
            ? GposSubtables.PairClasses([a], new Dictionary<int, int> { [a] = 1 }, new Dictionary<int, int> { [b] = 1 }, [[default, default], [default, ValueAdjustment.Advance(y)]])
            : GposSubtables.PairGlyphs(
                a,
                new PairRule(b, ValueAdjustment.Advance(y), ValueAdjustment.Advance(-x)),
                new PairRule(fixture.Id('x'), default, default),
                new PairRule(fixture.Id('y'), default, default));
        fixture.UseGpos("kern", single, fixture.Gpos.AddLookup(sizeof(ushort), 0, pair));
        var shaped = fixture.Shape("abazaa").Glyphs;
        return Matches(shaped[0], ShapingFixture.Advance + x + y, x, y) && Matches(shaped[1], ShapingFixture.Advance - (classes ? 0 : x), 0, 0)
            && Matches(shaped[^1], ShapingFixture.Advance + x, x, y) && Matches(shaped[^sizeof(ushort)], ShapingFixture.Advance + x, x, y);
    });

    /// <summary>Cursive joins keep the entry and exit anchors aligned in both writing directions.</summary>
    [Test]
    public void CursiveAnchorsMeet() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (exit, entry, rtl) =>
    {
        var fixture = new ShapingFixture();
        var a = fixture.AddMapped('a', rtl ? 'א' : 'a', ShapingFixture.Advance);
        var b = fixture.AddMapped('b', rtl ? 'ב' : 'b', ShapingFixture.Advance);
        var anchors = new Dictionary<int, Anchor?[]> { [a] = [null, new Anchor(exit, entry)], [b] = [new Anchor(entry, exit), null] };
        fixture.UseGpos("curs", fixture.Gpos.AddLookup(0x03, 0, GposSubtables.Cursive(anchors)));
        var shaped = fixture.Shape(rtl ? "אב" : "ab");
        var first = shaped.Glyphs[rtl ? 1 : 0];
        var second = shaped.Glyphs[rtl ? 0 : 1];
        return shaped.RightToLeft == rtl && Matches(first, rtl ? ShapingFixture.Advance - exit : exit, rtl ? -exit : 0, 0)
            && Matches(second, rtl ? entry : ShapingFixture.Advance - entry, rtl ? 0 : -entry, entry - exit);
    });

    /// <summary>A truncated anchor does not attach to an invented origin.</summary>
    [Test]
    public void AnchorRequiresBothCoordinates() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (x, y) =>
    {
        var bytes = OtCoverageFuzzTests.Words(1, x, y);
        return GposLookups.TryReadAnchor(bytes, 1, out var ax, out var ay) && ax == x && ay == y
            && !GposLookups.TryReadAnchor(bytes.AsSpan(0, bytes.Length - 1), 1, out _, out _)
            && !GposLookups.TryReadAnchor(bytes, 0, out _, out _) && !GposLookups.TryReadAnchor(bytes, int.MaxValue, out _, out _);
    });

    /// <summary>Compares a shaped position in ems with the expected design units.</summary>
    /// <param name="glyph">The positioned glyph.</param>
    /// <param name="advance">The horizontal advance.</param>
    /// <param name="x">The horizontal offset.</param>
    /// <param name="y">The vertical offset.</param>
    /// <returns>Whether all three measurements agree.</returns>
    internal static bool Matches(PdfShapedGlyph glyph, int advance, int x, int y) =>
        FuzzInputs.Near(glyph.Advance, advance / PdfFontSource.EmDivisor) && FuzzInputs.Near(glyph.OffsetX, x / PdfFontSource.EmDivisor) && FuzzInputs.Near(glyph.OffsetY, y / PdfFontSource.EmDivisor);
}
