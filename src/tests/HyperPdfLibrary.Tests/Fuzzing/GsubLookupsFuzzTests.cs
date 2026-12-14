// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks substitutions through shaped text and compares contextual formats with the same rule.</summary>
public sealed class GsubLookupsFuzzTests
{
    /// <summary>An absent substitution record or oversized sequence leaves its covered glyph unchanged.</summary>
    [Test]
    public void MissingSubstitutionRecordsPreserveTheGlyph() => Gen.Byte.Sample(static seed =>
    {
        var glyph = seed + 1;
        using var buffer = new GlyphBuffer(1);
        buffer.Add(new(glyph, 0, 'a'));
        var single = GsubSubtables.SingleList([glyph], []);
        var lists = new Dictionary<int, int[]> { [glyph] = Enumerable.Repeat(glyph, byte.MaxValue).ToArray() };
        var multiple = GsubSubtables.Multiple(lists);
        var run = new LayoutEngine(new(single), new(default), buffer, false, false);
        if (GsubLookups.Apply(run, 1, 0, 0, out _) || GsubLookups.Apply(run, byte.MaxValue, 0, 0, out _))
        {
            return false;
        }

        run.Begin(new(multiple), new(default), false, false);
        if (GsubLookups.Apply(run, sizeof(ushort), 0, 0, out _))
        {
            return false;
        }

        multiple.AsSpan(0x06, sizeof(ushort)).Clear();
        return !GsubLookups.Apply(run, sizeof(ushort), 0, 0, out _) && buffer.Count == 1 && buffer.Items[0].Glyph == glyph;
    });

    /// <summary>Only matching reverse contexts change, and alternate features use their one-based index without wrapping.</summary>
    [Test]
    public void ReverseAndAlternateLookupsRespectContext() => Gen.Byte.Sample(static seed =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("abcdxy");
        var a = fixture.Id('a');
        var x = fixture.Id('x');
        var y = fixture.Id('y');
        var options = new Dictionary<int, int[]> { [a] = fixture.Ids("bcd") };
        var alternates = fixture.Gsub.AddLookup(0x03, 0, GsubSubtables.Alternate(options));
        var reverse = fixture.Gsub.AddLookup(0x08, 0, GsubSubtables.ReverseChain([x], [[y]], [[a]], [fixture.Id('d')]));
        fixture.Gsub.AddScript("DFLT", fixture.Gsub.AddFeature("calt", reverse), fixture.Gsub.AddFeature("salt", alternates));
        var prefix = new string('y', 1 + (seed % 0x08));
        var text = $"{prefix}xaxyxaaxx";
        var baseResult = text.Replace("yxa", "yda", StringComparison.Ordinal);
        var pick = seed % 0x05;
        var selected = pick is > 0 and <= 0x03 ? "bcd"[pick - 1] : 'a';
        var withFeature = fixture.Shape(text, new(PdfWritingMode.Horizontal) { Features = [new("salt", pick)] });

        // The alternate lookup occurs first, so a changed 'a' can no longer satisfy the reverse lookup's lookahead.
        var expected = selected == 'a' ? baseResult : text.Replace('a', selected);
        return fixture.Shape(text).Letters == baseResult && withFeature.Letters == expected;
    });

    /// <summary>A ligature keeps ignored marks after the ligature. More marks than fit in one substitution leave the stream intact.</summary>
    [Test]
    public void SkippedMarksSurviveContraction() => Gen.Byte.Sample(static seed =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("fim");
        var ligature = fixture.AddUnmapped('F');
        var classes = new Dictionary<int, int> { [fixture.Id('f')] = GdefTable.Base, [fixture.Id('i')] = GdefTable.Base, [fixture.Id('m')] = GdefTable.Mark };
        fixture.Font.WithTable("GDEF", GdefTable.Build(classes, null, null));
        var rule = GsubSubtables.Ligature(fixture.Id('f'), new LigatureRule(ligature, fixture.Ids("i")));
        fixture.UseGsub("liga", fixture.Gsub.AddLookup(sizeof(uint), 0x08, rule));
        foreach (var count in new[] { seed % 0x10, 0x40 + (seed % 0x10) })
        {
            var marks = new string('m', count);
            var text = $"f{marks}i";
            var result = fixture.Shape(text);
            if (result.Letters != (count < 0x40 ? $"F{marks}" : text))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Contextual substitution in glyph, class and coverage form matches exactly the same neighbours.</summary>
    [Test]
    public void ContextFormatsReplaceTheSameLetters() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, matchFirst, matchLast) =>
    {
        var text = $"{new string('x', seed % 0x08)}{(matchFirst ? 'a' : 'x')}{(matchLast ? 'b' : 'x')}xababb";
        foreach (var format in new[] { 0, 1, sizeof(ushort) })
        {
            var fixture = new ShapingFixture();
            fixture.AddAll("abcx");
            var a = fixture.Id('a');
            var b = fixture.Id('b');
            var inner = fixture.Gsub.AddLookup(1, 0, GsubSubtables.SingleList([b], [fixture.Id('c')]));
            var action = new LookupRecord(1, inner);
            var rule = format switch
            {
                0 => GsubSubtables.ContextGlyphs(a, [b], action),
                1 => GsubSubtables.ContextClasses([a], new Dictionary<int, int> { [a] = 1, [b] = sizeof(ushort) }, 1, [sizeof(ushort)], action),
                _ => GsubSubtables.ContextCoverage([[a], [b]], action),
            };
            fixture.UseGsub("calt", fixture.Gsub.AddLookup(0x05, 0, rule));
            var result = fixture.Shape(text);
            if (result.Letters != text.Replace("ab", "ac", StringComparison.Ordinal) || !result.Glyphs.Select(static g => g.Cluster).SequenceEqual(Enumerable.Range(0, text.Length)))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>A ligature contracts two input characters; a multiple substitution expands one input and keeps its cluster.</summary>
    [Test]
    public void LigaturesAndExpansionsKeepOriginalClusters() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, expand) =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("abxy");
        var prefix = new string('y', seed % 0x08);
        var text = $"{prefix}{(expand ? "a" : "ab")}y";
        var lookup = expand
            ? fixture.Gsub.AddLookup(0x02, 0, GsubSubtables.Multiple(new Dictionary<int, int[]> { [fixture.Id('a')] = fixture.Ids("xx") }))
            : fixture.Gsub.AddLookup(0x04, 0, GsubSubtables.Ligature(fixture.Id('a'), new LigatureRule(fixture.Id('x'), fixture.Ids("b"))));
        fixture.UseGsub("liga", lookup);
        var shaped = fixture.Shape(text);
        return shaped.Letters == $"{prefix}{(expand ? "xx" : "x")}y" && shaped.Glyphs[prefix.Length].Cluster == prefix.Length
            && (!expand || shaped.Glyphs[prefix.Length + 1].Cluster == prefix.Length) && shaped.Glyphs[^1].Cluster == text.Length - 1;
    });

    /// <summary>Ligature IDs are local to a run and cannot wrap at the end of the signed range.</summary>
    [Test]
    public void LigatureIdsDoNotWrap() => Gen.Byte.Sample(static seed =>
    {
        using var run = new GlyphBuffer(1);
        run.LigatureIds = int.MaxValue - seed - 1;
        var expected = run.LigatureIds;
        while (expected < int.MaxValue)
        {
            expected++;
            if (GsubLookups.NextLigatureId(ref run.LigatureIds) != expected)
            {
                return false;
            }
        }

        try
        {
            _ = GsubLookups.NextLigatureId(ref run.LigatureIds);
            return false;
        }
        catch (PdfException)
        {
            run.Clear(1);
            return GsubLookups.NextLigatureId(ref run.LigatureIds) == 1;
        }
    });
}
