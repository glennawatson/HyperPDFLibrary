// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks nested lookup state, skipped glyph classes and feature masks on forward and reverse scans.</summary>
public sealed class LayoutEngineFuzzTests
{
    /// <summary>A deletion can revisit the same position; other lookups must advance even if they return it unchanged.</summary>
    [Test]
    public void LookupProgressAccountsForDeletions() => Gen.Byte.Sample(static index =>
    {
        var length = index + sizeof(ushort);
        return LayoutEngine.ContinueAt(index, index, length, length - 1) == index
            && LayoutEngine.ContinueAt(index, index, length, length) == index + 1
            && LayoutEngine.ContinueAt(index, index + sizeof(ushort), length, length) == length;
    });

    /// <summary>Lookup flags filter base, ligature and mark glyphs independently of the feature mask.</summary>
    [Test]
    public void StageFiltersClassesAndFeatures() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, reverse) =>
    {
        var glyph = seed + 1;
        var classes = new Dictionary<int, int> { [glyph] = GdefTable.Mark };
        var definitions = new OtGdef(GdefTable.Build(classes, new Dictionary<int, int> { [glyph] = 1 }, [[glyph], []]));
        using var buffer = new GlyphBuffer(sizeof(uint));
        foreach (var flags in new[] { 0, 0x02, 0x04, 0x08, LayoutEngine.UseMarkFilteringSet, 0x0100, 0x0200 })
        {
            foreach (var markSet in new[] { 0, 1 })
            {
                var builder = new LayoutTableBuilder();
                var type = reverse ? 0x08 : 0x07;
                var substitution = reverse
                    ? GsubSubtables.ReverseChain([glyph], [], [], [glyph + 1])
                    : GsubSubtables.Extension(1, GsubSubtables.SingleDelta([glyph], 1));
                var lookup = builder.AddLookupWithMarkSet(type, flags, flags == LayoutEngine.UseMarkFilteringSet ? markSet : -1, [substitution]);
                var layout = new OtLayoutTable(builder.Build());
                var run = new LayoutEngine(layout, definitions, buffer, false, false);
                buffer.Clear(sizeof(uint));
                foreach (var glyphClass in new[] { GdefTable.Base, GdefTable.Ligature, GdefTable.Mark, 0 })
                {
                    buffer.Add(new(glyph, 0, 'a') { GlyphClass = glyphClass, Mask = glyphClass == 0 ? 0 : 1U });
                }

                run.RunStage([new(-1, 1, 1), new(lookup, 1, 1)]);
                if (run.LookupFlags != flags || run.ApplyNested(-1, 0) || run.ApplyNested(lookup, -1) || run.ApplyNested(lookup, buffer.Count))
                {
                    return false;
                }

                var index = 0;
                foreach (var item in buffer.Items)
                {
                    var skipped = index switch
                    {
                        0 => flags == 0x02,
                        1 => flags == 0x04,
                        sizeof(ushort) => flags is 0x08 or 0x0200 || (flags == LayoutEngine.UseMarkFilteringSet && markSet != 0),
                        _ => false,
                    };
                    if (item.Glyph != (skipped || item.Mask == 0 ? glyph : glyph + 1)
                        || (skipped && run.ApplyNested(lookup, index)))
                    {
                        return false;
                    }

                    index++;
                }

                var previous = run.PreviousUnskipped(buffer.Count - 1);
                if (previous != (run.IsSkipped(buffer.Count - sizeof(ushort)) ? 1 : buffer.Count - sizeof(ushort)))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>A self-referencing contextual lookup terminates without replacing any glyph.</summary>
    [Test]
    public void RecursiveContextPreservesTheGlyph() => Gen.Byte.Sample(static seed =>
    {
        var glyph = seed + 1;
        var builder = new LayoutTableBuilder();
        var lookup = builder.AddLookup(0x05, 0, GsubSubtables.ContextCoverage([[glyph]], new LookupRecord(0, 0)));
        using var buffer = new GlyphBuffer(1);
        buffer.Add(new(glyph, 0, 'a'));
        var run = new LayoutEngine(new(builder.Build()), new(default), buffer, false, false);
        run.RunStage([new(lookup, ShapeMasks.Global, 1)]);
        return buffer.Count == 1 && buffer.Items[0].Glyph == glyph && run.LookupFlags == 0;
    });
}
