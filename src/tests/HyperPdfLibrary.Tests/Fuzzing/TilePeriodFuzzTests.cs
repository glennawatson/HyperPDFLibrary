// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which neighbouring cells reach a tiling pattern's period in either renderer.</summary>
public sealed class TilePeriodFuzzTests
{
    /// <summary>Indices round outwards, stay bounded, and fall back to the centre cell when the step is zero.</summary>
    [Test]
    public void BothRenderersBoundRepeatIndices() => Gen.SByte.Sample(static distance =>
    {
        const int limit = 64;
        foreach (var step in new[] { 0, 1, sizeof(ushort) })
        {
            foreach (var upper in new[] { true, false })
            {
                var ratio = distance / (double)step;
                var rounded = upper ? Math.Ceiling(ratio) : Math.Floor(ratio);
                var expected = step == 0 ? 0 : (int)Math.Clamp(rounded, -limit, limit);
                if (TilePeriod.CopyIndex(distance, step, upper) != expected || TileComposer.CopyIndex(distance, step, upper) != expected)
                {
                    return false;
                }
            }
        }

        return true;
    });
}
