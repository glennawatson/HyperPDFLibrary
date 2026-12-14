// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.CMaps;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks interval merging and precedence against a per-code lookup.</summary>
public sealed class CodeRangeMapBuilderFuzzTests
{
    /// <summary>Adjacent runs can merge without changing overlaps or wrapping from the maximum code to zero.</summary>
    [Test]
    public void MergingPreservesEveryMapping() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (a, b) =>
    {
        var builder = new CodeRangeMapBuilder();
        var empty = builder.Build(true);
        builder.Add(1, 0, a);
        builder.Add(0, uint.MaxValue, a);
        builder.Add(0, 0, a);
        builder.Add(1, 1, a + 1);
        var first = (uint)Math.Min(a, b) + 1;
        var last = (uint)Math.Max(a, b) + 1;
        builder.Add(first, last, b);
        builder.Add(first, first, a);
        var entries = builder.Entries.ToArray();
        var merged = builder.Build(true);
        for (uint code = 0; code <= byte.MaxValue + 1; code++)
        {
            var expected = entries.Where(entry => entry.Low <= code && code <= entry.High).OrderBy(static entry => entry.Low).ThenBy(static entry => entry.Order).Last();
            if (!merged.TryFind(code, out var offset, out var value) || offset + (long)value != code - expected.Low + (long)expected.Value)
            {
                return false;
            }
        }

        return !empty.TryFind(a, out _, out _) && builder.Count == entries.Length && builder.MaxValue == (long)uint.MaxValue + a
            && merged.TryFind(uint.MaxValue, out var distance, out var baseValue) && distance == uint.MaxValue && baseValue == a;
    });
}
