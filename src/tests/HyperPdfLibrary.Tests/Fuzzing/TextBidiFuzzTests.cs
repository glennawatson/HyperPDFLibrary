// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks direction detection and index permutations for mixed-direction lines.</summary>
public sealed class TextBidiFuzzTests
{
    /// <summary>The highest implicit level for the supported paragraph directions.</summary>
    private const int MaxLevel = 2;

    /// <summary>Resolving weak and neutral classes keeps the level of each character attached to its original index.</summary>
    [Test]
    public void ReorderingPreservesEveryCharacterAndLevel() =>
        Gen.Select(Gen.Enum<TextBidiClass>().Array[0, FuzzInputs.MaximumTokens], Gen.Bool).Sample(static (types, rightToLeft) =>
        {
            var hasRightLetter = types.Contains(TextBidiClass.R) || types.Contains(TextBidiClass.AL);
            var canReorder = hasRightLetter || types.Contains(TextBidiClass.AN);
            var rightLine = hasRightLetter && !types.Contains(TextBidiClass.L);
            if (canReorder != TextBidi.NeedsReordering(types) || rightLine != TextBidi.IsRightToLeftLine(types))
            {
                return false;
            }

            var levels = new byte[types.Length];
            var order = new int[types.Length];
            var baseLevel = rightToLeft ? 1 : 0;
            TextBidi.ResolveLevels((TextBidiClass[])types.Clone(), baseLevel, levels);
            var original = (byte[])levels.Clone();
            TextBidi.Reorder(levels, order);
            return order.Order().SequenceEqual(Enumerable.Range(0, types.Length))
                && order.Select(index => original[index]).SequenceEqual(levels)
                && Array.TrueForAll(levels, level => level >= baseLevel && level <= MaxLevel);
        });
}
