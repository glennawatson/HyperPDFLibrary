// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that dash effects belong to a recording cache and are reused only for matching strokes.</summary>
public sealed class DashEffectCacheFuzzTests
{
    /// <summary>Invalid or subpixel dash cycles all draw as solid lines.</summary>
    private static readonly float[][] SolidPatterns = [[0], [float.NaN], [float.Epsilon]];

    /// <summary>Equal settings reuse a native effect; phase, scale and dash-array identity each invalidate it.</summary>
    [Test]
    public void EntriesFollowStrokeState() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, odd) =>
    {
        float[] pattern = odd ? [0, seed + 1, -1] : [0, seed + 1];
        using var cache = new DashEffectCache();
        var first = cache.Get(pattern, seed, 1);
        if (first is null || !ReferenceEquals(first, cache.Get(pattern, seed, 1)) || cache.Get(default, seed, 1) is not null)
        {
            return false;
        }

        var shifted = cache.Get(pattern, seed + 1, 1);
        var scaled = cache.Get(pattern, seed + 1, 1 + 1);
        var copied = cache.Get(pattern.ToArray(), seed + 1, 1 + 1);
        cache.Clear();
        return shifted is not null && scaled is not null && copied is not null && !ReferenceEquals(first, shifted)
            && !ReferenceEquals(shifted, scaled) && !ReferenceEquals(scaled, copied)
            && Array.TrueForAll(SolidPatterns, lengths => cache.Get(lengths, seed, 1) is null) && SkiaDash.Create(default, seed, 1) is null;
    });
}
