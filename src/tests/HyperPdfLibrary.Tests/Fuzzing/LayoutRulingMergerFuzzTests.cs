// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the position and orientation of joined table borders.</summary>
public sealed class LayoutRulingMergerFuzzTests
{
    /// <summary>Joining sorts pieces before measuring gaps and never joins across distinct axes or orientations.</summary>
    [Test]
    public void OnlyCollinearPiecesWithinToleranceJoin() =>
        Gen.Select(Gen.Short, Gen.Short, Gen.Bool).Sample(static (x, y, horizontal) =>
        {
            const int length = 8;
            var first = Rule(x, y, x + length, horizontal);
            var second = Rule(x + length + LayoutRulingMerger.JoinTolerance, y + 1, x + length + length, horizontal);
            var separate = Rule(x + length + length + LayoutRulingMerger.JoinTolerance + 1, y, x + (length * length), horizontal);
            var parallel = Rule(x, y + length, x + length, horizontal);
            var crossing = Rule(x, y, x + length, !horizontal);
            LayoutRuling[] input = [separate, parallel, second, crossing, first];
            var output = new LayoutRuling[input.Length];
            var count = LayoutRulingMerger.Merge(input, output);
            var kept = output.AsSpan(0, count);
            var joined = new LayoutRuling(first.Bounds.Union(second.Bounds), horizontal);
            return count == input.Length - 1 && kept.Contains(joined) && kept.Contains(crossing) && kept.Contains(parallel) && kept.Contains(separate);
        });

    /// <summary>Builds a border one point wide along the requested axis.</summary>
    /// <param name="from">Its start.</param>
    /// <param name="axis">Its perpendicular position.</param>
    /// <param name="to">Its end.</param>
    /// <param name="horizontal">Whether the border is horizontal.</param>
    /// <returns>The border.</returns>
    private static LayoutRuling Rule(float from, float axis, float to, bool horizontal) =>
        new(horizontal ? new(from, axis, to, axis + 1) : new(axis, from, axis + 1, to), horizontal);
}
