// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph coverage offsets in OpenType contextual lookups.</summary>
public sealed class CoverageMatcherFuzzTests
{
    /// <summary>Switching offset arrays retains the subtable base and selects the corresponding glyph list.</summary>
    [Test]
    public void ArraysReferToDifferentGlyphs() => Gen.Byte.Sample(static seed =>
    {
        var first = CommonTables.Coverage([seed]);
        var second = CommonTables.Coverage([seed + 1]);
        byte[] table = [0, sizeof(int), 0, (byte)(sizeof(int) + first.Length), .. first, .. second];
        var before = new CoverageMatcher(0, 0);
        var after = before.At(sizeof(short));
        return before.Matches(table, seed, 0) && before.Matches(table, seed + 1, 1) && after.Matches(table, seed + 1, 0) && !after.Matches(table, seed, 0);
    });
}
