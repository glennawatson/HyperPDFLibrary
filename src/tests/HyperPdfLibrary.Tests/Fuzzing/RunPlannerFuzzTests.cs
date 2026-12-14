// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks cluster grouping, logical extraction spans and replacement text policy.</summary>
public sealed class RunPlannerFuzzTests
{
    /// <summary>Out-of-range clusters clamp to the text. Ligatures, split clusters and repeated glyphs follow the requested replacement policy.</summary>
    [Test]
    public void LogicalTextRangesRemainValidInAnyDrawingOrder() => Gen.Byte.Sample(static seed =>
    {
        var text = $"abc{(char)('d' + (seed % 0x04))}";
        foreach (var policy in Enum.GetValues<PdfActualTextPolicy>())
        {
            var use = new EmbeddedGlyphUse(byte.MaxValue, null);
            PdfShapedGlyph[] glyphs = [new(1, 0x03, 1, 0, 0), new(1, -1, 1, 0, 0), new(1, sizeof(ushort), 1, 0, 0), new(1, sizeof(ushort), 1, 0, 0), new(1, text.Length + 1, 1, 0, 0)];
            List<ClusterGroup> groups = [];
            RunPlanner.Plan(text, [], policy, use, groups);
            RunPlanner.Plan(text, glyphs, policy, use, groups);
            var marked = policy != PdfActualTextPolicy.Never;
            ClusterGroup[] expected = [new(0, 1, 0x03, 1, false), new(1, 1, 0, sizeof(ushort), marked), new(sizeof(ushort), sizeof(ushort), sizeof(ushort), 1, marked),
                new(sizeof(uint), 1, sizeof(uint), 0, false)];
            if (!groups.SequenceEqual(expected) || RunPlanner.AnyMarked(groups) != marked)
            {
                return false;
            }

            groups.Clear();
            var fresh = new EmbeddedGlyphUse(byte.MaxValue, null);
            RunPlanner.Plan(text, [new(1, 0, 1, 0, 0), new(1, 0x03, 1, 0, 0)], policy, fresh, groups);
            if (groups[0].Mark != (policy == PdfActualTextPolicy.Ligatures) || groups[1].Mark != marked)
            {
                return false;
            }

            groups.Clear();
            RunPlanner.Plan(text, [new(1, text.Length + 1, 1, 0, 0)], policy, fresh, groups);
            if (groups is not [{ TextLength: 0, Mark: false }])
            {
                return false;
            }
        }

        return true;
    });
}
