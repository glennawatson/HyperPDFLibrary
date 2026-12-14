// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Accessibility;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that criterion numbers are sorted numerically rather than lexically.</summary>
public sealed class StandardsRulePlansFuzzTests
{
    /// <summary>A criterion precedes its subcriteria; a shared prefix does not change the ordering of distinct last parts.</summary>
    [Test]
    public void NumericPartsAndPrefixLengthDecideOrder() =>
        Gen.Select(Gen.Byte, Gen.UShort, Gen.UShort).Sample(static (prefix, a, b) =>
        {
            var parent = prefix.ToString(CultureInfo.InvariantCulture);
            var first = string.Create(CultureInfo.InvariantCulture, $"{parent}.{a}");
            var second = string.Create(CultureInfo.InvariantCulture, $"{parent}.{b}");
            return StandardsRulePlans.CompareNumbers(parent, first) < 0 && StandardsRulePlans.CompareNumbers(first, parent) > 0
                && StandardsRulePlans.CompareNumbers(first, first) == 0 && Math.Sign(StandardsRulePlans.CompareNumbers(first, second)) == Math.Sign(a.CompareTo(b));
        });
}
