// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares what two layout passes found.</summary>
public sealed class LayoutResolutionFuzzTests
{
    /// <summary>The most column regions of a pass.</summary>
    private const int MostRegions = 4;

    /// <summary>The number of pairs of passes.</summary>
    private const int Samples = 1000;

    /// <summary>A height change too large to be the same column.</summary>
    private const float Moved = 10F;

    /// <summary>A pass matches one with the same column regions and no other.</summary>
    [Test]
    public void PassesMatchOnlyWithTheSameRegions() =>
        Gen.Select(Gen.Int[0, MostRegions], Gen.Int[0, MostRegions], Gen.Int[0, MostRegions], Gen.Bool).Sample(
            static (regions, otherRegions, shift, moved) =>
            {
                var first = Make(regions, 0, 0F);
                var second = Make(otherRegions, shift, moved ? Moved : 0F);
                var same = regions == otherRegions && (regions == 0 || (shift == 0 && !moved));
                return first.SameAs(second) == same;
            },
            iter: Samples);

    /// <summary>Makes what a pass found: some column regions.</summary>
    /// <param name="regions">The number of regions.</param>
    /// <param name="shift">What is added to each region's number.</param>
    /// <param name="moved">What is added to each region's height.</param>
    /// <returns>The values.</returns>
    private static LayoutResolution Make(int regions, int shift, float moved)
    {
        var resolution = new LayoutResolution();
        for (var i = 0; i < regions; i++)
        {
            resolution.Regions.Add(i + shift, i + moved);
        }

        return resolution;
    }
}
