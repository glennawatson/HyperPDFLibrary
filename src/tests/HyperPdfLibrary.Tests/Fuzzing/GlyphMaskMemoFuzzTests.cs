// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks local and shared glyph masks across cache hits, replacement and eviction.</summary>
public sealed class GlyphMaskMemoFuzzTests
{
    /// <summary>The current budget of the shared image cache in bytes.</summary>
    private const long Budget = 32L << 20;

    /// <summary>Two recording devices share their masks but discard entries from an earlier cache generation.</summary>
    [Test]
    public void SharedGenerationInvalidatesLocalEntries() => Gen.Byte.Sample(static code =>
    {
        using var surface = SKSurface.Create(new SKImageInfo(1, 1));
        using var image = surface.Snapshot();
        var key = new GlyphMaskKey(image, code, 1, 0, 0, 1, 0, 0, 0, GlyphMaskEdges.Smooth, 0, 0);
        var next = key with { Code = code + 1 };
        var shared = new SkiaGlyphMasks();
        var local = new GlyphMaskMemo();
        var second = new GlyphMaskMemo();
        var mask = new GlyphMask(image, null, 0, 0, Budget);
        if (local.TryGet(shared, key, out _) || local.Add(shared, key, mask) != mask || shared.Count != 1 || shared.Bytes != Budget
            || !second.TryGet(shared, key, out var fromShared) || !local.TryGet(shared, key, out var fromLocal) || !ReferenceEquals(mask, fromShared)
            || !ReferenceEquals(mask, fromLocal) || !ReferenceEquals(mask, second.Add(shared, key, mask with { Left = 1 })))
        {
            return false;
        }

        var before = shared.Generation;
        var replacement = new GlyphMask(image, image, -1, 1, 1 + code);
        return !local.TryGet(shared, next, out _) && local.Add(shared, next, replacement) == replacement
            && !second.TryGet(shared, key, out _) && second.TryGet(shared, next, out var found) && ReferenceEquals(replacement, found)
            && shared.Generation == before + 1 && shared.Count == 1 && shared.Bytes == replacement.Bytes
            && replacement.Width == image.Width && replacement.Height == image.Height;
    });

    /// <summary>Shape, origin within a pixel, tint and glyph identity are all part of the cache key.</summary>
    [Test]
    public void KeyEqualitySeparatesGlyphsAndStyles() => Gen.Byte.Sample(static code =>
    {
        var owner = new string('g', code + 1);
        var key = new GlyphMaskKey(owner, code, 1, 0, 0, 1, 0, 0, 0, GlyphMaskEdges.Smooth, 0, 0);
        var equal = key with { Owner = new string('g', code + 1) };
        GlyphMaskKey[] different =
        [
            key with { Owner = "different" }, key with { Code = -1 }, key with { A = 0 }, key with { B = 1 }, key with { C = 1 },
            key with { D = 0 }, key with { Shift = 1 }, key with { SubX = 1 }, key with { SubY = 1 },
            key with { Edges = GlyphMaskEdges.Lcd }, key with { Contrast = 1 }, key with { Color = 1 },
        ];
        return equal == key && equal.GetHashCode() == key.GetHashCode() && Array.TrueForAll(different, other => other != key);
    });
}
