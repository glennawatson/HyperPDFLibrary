// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph cache equality, packed row storage and eviction at its byte limit.</summary>
public sealed class GlyphCoverageCacheFuzzTests
{
    /// <summary>All geometric fields and object identities participate in matching, while a re-created key finds the original tile.</summary>
    [Test]
    public void CoverageKeyDistinguishesEveryField() => Gen.Byte.Sample(static seed =>
    {
        var outline = PdfPath.Empty;
        byte[] table = [seed];
        var key = new GlyphCoverageKey(outline, seed, seed, seed, seed, seed, seed, table);
        var copy = key with { Outline = outline };
        var cache = new GlyphCoverageCache();
        var area = cache.Add(key, -1, 1, 1, sizeof(ushort));
        cache.Row(area, 0)[0] = seed;
        cache.Row(area, 1)[0] = (byte)~seed;
        GlyphCoverageKey[] different =
        [
            key with { Outline = new() }, key with { A = seed + 1 }, key with { B = seed + 1 }, key with { C = seed + 1 }, key with { D = seed + 1 },
            key with { SubX = (byte)~seed }, key with { SubY = (byte)~seed }, key with { Table = [seed] },
        ];
        return key == copy && key.GetHashCode() == copy.GetHashCode() && cache.TryGet(copy, out var found) && found == area
            && found is { Offset: 0, Left: -1, Top: 1, Width: 1, Height: sizeof(ushort) } && cache.Row(found, 0)[0] == seed && cache.Row(found, 1)[0] == (byte)~seed
            && Array.TrueForAll(different, candidate => candidate != key && !cache.TryGet(candidate, out _));
    });

    /// <summary>Growth keeps old row offsets valid until a new glyph would exceed the limit, when the old entries are evicted.</summary>
    [Test]
    public void StorageGrowsThenStartsAgain() => Gen.Byte.Sample(static seed =>
    {
        const int capacity = 1 << 21;
        var cache = new GlyphCoverageCache();
        var first = new GlyphCoverageKey(PdfPath.Empty, seed, 0, 0, 1, 0, 0, null);
        var next = first with { B = 1 };
        var last = first with { D = 0 };
        var area = cache.Add(first, 0, 0, 1, 1);
        cache.Row(area, 0)[0] = seed;
        var large = cache.Add(next, 0, 0, capacity - 1, 1);
        if (large.Offset != 1 || cache.Row(area, 0)[0] != seed || cache.Count != sizeof(ushort))
        {
            return false;
        }

        var small = cache.Add(last, 0, 0, 1, 1);
        if (small.Offset != 0 || cache.TryGet(first, out _) || cache.TryGet(next, out _) || cache.Count != 1)
        {
            return false;
        }

        cache.Clear();
        return cache.Count == 0 && !cache.TryGet(last, out _);
    });
}
