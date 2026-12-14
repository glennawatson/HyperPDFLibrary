// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks class membership from contiguous arrays and disjoint ranges.</summary>
public sealed class OtClassDefFuzzTests
{
    /// <summary>Class definitions agree inside, outside and between the two ranges.</summary>
    [Test]
    public void ClassTablesAgree() => Gen.Byte.Sample(static seed =>
    {
        const int ranges = 2;
        var tail = seed + sizeof(uint);
        var array = OtCoverageFuzzTests.Words(1, seed, sizeof(uint) + 1, seed + 1, seed + 1, 0, 0, seed + ranges);
        var range = OtCoverageFuzzTests.Words(ranges, ranges, seed, seed + 1, seed + 1, tail, tail, seed + ranges);
        for (var g = seed - 1; g <= tail + 1; g++)
        {
            var firstClass = g >= seed && g <= seed + 1 ? seed + 1 : 0;
            var expected = g == tail ? seed + ranges : firstClass;
            if (OtClassDef.ClassOf(array, 1, g) != expected || OtClassDef.ClassOf(range, 1, g) != expected)
            {
                return false;
            }
        }

        return OtClassDef.ClassOf(array, 0, seed) == 0 && OtClassDef.ClassOf(array, array.Length, seed) == 0 && OtClassDef.ClassOf(OtCoverageFuzzTests.Words(0), 1, seed) == 0;
    });
}
