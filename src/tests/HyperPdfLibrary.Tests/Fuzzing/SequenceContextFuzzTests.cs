// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.TestAssets.Shaping;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks chained context matching and the positions of later nested substitutions.</summary>
public sealed class SequenceContextFuzzTests
{
    /// <summary>A covered glyph with no rule set for its class leaves both substitution and positioning unchanged.</summary>
    [Test]
    public void MissingClassSetsLeaveTheRunIntact() => Gen.Byte.Sample(static seed =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("ab");
        var a = fixture.Id('a');
        var b = fixture.Id('b');
        var classes = new Dictionary<int, int> { [a] = 1, [b] = 0 };
        foreach (var chain in new[] { false, true })
        {
            var rule = chain
                ? GsubSubtables.ChainClasses([a], classes, 1, [], [0], [], new LookupRecord(0, 0))
                : GsubSubtables.ContextClasses([a], classes, 1, [0], new LookupRecord(0, 0));
            var count = chain ? 0x0A : 0x06;
            foreach (var field in new[] { count, count + sizeof(uint) })
            {
                var data = (byte[])rule.Clone();
                data.AsSpan(field, sizeof(ushort)).Clear();
                fixture.UseGsub("calt", fixture.Gsub.AddLookup(chain ? 0x06 : 0x05, 0, data));
                fixture.UseGpos("kern", fixture.Gpos.AddLookup(chain ? 0x08 : 0x07, 0, data));
            }
        }

        var text = $"ab{new string('a', seed % 0x08)}";
        var output = fixture.Shape(text);
        return output.Letters == text && Array.TrueForAll(output.Glyphs, static glyph => GposLookupsFuzzTests.Matches(glyph, ShapingFixture.Advance, 0, 0));
    });

    /// <summary>Each chained format requires the same backtrack, input and lookahead. Later records follow an expanded input glyph.</summary>
    [Test]
    public void ChainedRulesFollowExpandedInputs() => Gen.Byte.Sample(static seed =>
    {
        var prefix = new string('y', seed % 0x08);
        var text = $"{prefix}bcdxabcyxbcdxacdabcdabcdabc";
        foreach (var format in new[] { 1, sizeof(ushort), 0x03 })
        {
            var fixture = new ShapingFixture();
            fixture.AddAll("abcdxy");
            var a = fixture.Id('a');
            var b = fixture.Id('b');
            var c = fixture.Id('c');
            var d = fixture.Id('d');
            var expand = fixture.Gsub.AddLookup(sizeof(ushort), 0, GsubSubtables.Multiple(new Dictionary<int, int[]> { [b] = fixture.Ids("xx") }));
            var single = fixture.Gsub.AddLookup(1, 0, GsubSubtables.SingleList([c], [fixture.Id('y')]));
            LookupRecord[] actions = [new(byte.MaxValue, expand), new(0, expand), new(1, single)];
            var rule = format switch
            {
                1 => GsubSubtables.ChainGlyphs(b, [a], [c], [d], actions),
                sizeof(ushort) => GsubSubtables.ChainClasses([b], new Dictionary<int, int> { [a] = a, [b] = b, [c] = c, [d] = d }, b, [a], [c], [d], actions),
                _ => GsubSubtables.ChainCoverage([[a]], [[b], [c]], [[d]], actions),
            };
            fixture.UseGsub("calt", fixture.Gsub.AddLookup(0x06, 0, rule));
            var output = fixture.Shape(text);
            if (output.Letters != text.Replace("abcd", "axxyd", StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Rules with missing offsets, out-of-range rule sets or excessive input counts do not change the glyph stream.</summary>
    [Test]
    public void IncompleteRuleSetsDoNotSubstitute() => Gen.Byte.Sample(static seed =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("abx");
        var a = fixture.Id('a');
        var b = fixture.Id('b');
        var substitute = fixture.Gsub.AddLookup(1, 0, GsubSubtables.SingleList([a], [fixture.Id('x')]));
        LookupRecord[] actions = [new(0, substitute)];
        var glyphs = GsubSubtables.ContextGlyphs(a, [b], actions);
        var chain = GsubSubtables.ChainGlyphs(a, [], [b], [], actions);
        var lookups = new List<int>();
        foreach (var entry in new[] { glyphs, chain })
        {
            const int countOffset = 4;
            const int setOffset = 6;
            var set = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(entry.AsSpan(setOffset));
            foreach (var offset in new[] { 0, countOffset, setOffset, set + sizeof(ushort) })
            {
                var bad = (byte[])entry.Clone();
                bad.AsSpan(offset, sizeof(ushort)).Clear();
                var type = ReferenceEquals(entry, chain) ? 0x06 : 0x05;
                lookups.Add(fixture.Gsub.AddLookup(type, 0, bad));
            }
        }

        var oversized = Enumerable.Repeat(new[] { b }, byte.MaxValue + seed).Prepend(new[] { a }).ToArray();
        lookups.Add(fixture.Gsub.AddLookup(0x05, 0, GsubSubtables.ContextCoverage(oversized, actions)));
        fixture.UseGsub("calt", [.. lookups]);
        var text = $"ab{new string('b', byte.MaxValue + seed)}";
        return fixture.Shape(text).Letters == text;
    });
}
