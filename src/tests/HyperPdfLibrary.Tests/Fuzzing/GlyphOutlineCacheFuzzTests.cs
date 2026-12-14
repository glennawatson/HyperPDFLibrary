// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph outline identity and blank caching on either side of a page boundary.</summary>
public sealed class GlyphOutlineCacheFuzzTests
{
    /// <summary>The first published path wins even when a nested build completes the same slot before the outer build returns.</summary>
    [Test]
    public void FirstCompletedOutlineWins() => Gen.Byte.Sample(static seed =>
    {
        var builder = new PdfPathBuilder();
        builder.AddRect(new(0, 0, seed + 1, 1));
        var expected = builder.Detach();
        var cache = new GlyphOutlineCache();
        foreach (var slot in new[] { (int)seed, byte.MaxValue + seed + 1, GlyphOutlineCache.SlotCount - 1 })
        {
            var obtained = cache.GetOrBuild(slot, expected, (path, index) =>
            {
                _ = cache.GetOrBuild(index, path, static (ready, _) => ready);
                return null;
            });
            if (!ReferenceEquals(obtained, expected) || !ReferenceEquals(obtained, cache.GetOrBuild(slot, seed, static (_, _) => throw new InvalidOperationException())))
            {
                return false;
            }
        }

        return cache.GetOrBuild(-1, seed, static (_, _) => throw new InvalidOperationException()) is null
            && cache.GetOrBuild(GlyphOutlineCache.SlotCount, seed, static (_, _) => throw new InvalidOperationException()) is null
            && cache.GetOrBuild(ushort.MaxValue - 1, seed, static (_, _) => null) is null
            && cache.GetOrBuild(ushort.MaxValue - 1, seed, static (_, _) => throw new InvalidOperationException()) is null
            && cache.GetOrBuild(ushort.MaxValue - sizeof(ushort), seed, static (_, _) => PdfPath.Empty) is null;
    });
}
