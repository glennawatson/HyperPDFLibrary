// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph sets against a sorted collection across word boundaries and the separate overflow range.</summary>
public sealed class CodeBitSetFuzzTests
{
    /// <summary>The first code of the next word.</summary>
    private const int Word = 64;

    /// <summary>The set union has no duplicates, and its bit walk excludes values stored in the overflow set.</summary>
    [Test]
    public void BitWalkAgreesWithSortedCodes() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (start, overflow, pooled) =>
        {
            using var left = new CodeBitSet(pooled);
            using var right = new CodeBitSet();
            SortedSet<int> expected = [];
            int[] codes = [start, Word, Word - 1, Word + start, CodeBitSet.BitLimit - 1];
            if (left.NextBit(-1) != CodeBitSet.NoBit || left.Contains(start) || left.Contains(-1))
            {
                return false;
            }

            foreach (var code in codes)
            {
                if (left.Add(code) != expected.Add(code) || left.Add(code) || !left.Contains(code))
                {
                    return false;
                }
            }

            _ = right.Add(0);
            _ = expected.Add(0);
            if (overflow)
            {
                _ = right.Add(CodeBitSet.BitLimit);
                _ = right.Add(-1);
            }

            left.UnionWith(right);
            right.UnionWith(left);
            var seen = new List<int>();
            for (var value = left.NextBit(0); value != CodeBitSet.NoBit; value = left.NextBit(value + 1))
            {
                seen.Add(value);
            }

            return seen.SequenceEqual(expected) && left.Contains(-1) == overflow && left.Contains(CodeBitSet.BitLimit) == overflow
                && left.Count == expected.Count + (left.Overflow?.Count ?? 0) && right.Count == left.Count;
        });
}
