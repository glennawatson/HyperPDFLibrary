// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the byte budget, cache key and publication of compressed font programs.</summary>
public sealed class FontStreamCacheFuzzTests
{
    /// <summary>Stale writers reuse an equal program, but must not lose a different program even when the hashes collide.</summary>
    [Test]
    public void StalePublishersPreserveDistinctPrograms() => Gen.Byte.Sample(static key =>
    {
        var old = FontStreamCacheState.Empty;
        var state = old;
        var first = new FontStreamCacheEntry(key, [key], [key]);
        var other = new FontStreamCacheEntry(key, [(byte)~key], [(byte)~key]);
        var published = FontStreamCache.Publish(ref state, old, first, sizeof(uint), byte.MaxValue);
        var duplicate = first with { Source = [key], Compressed = [key] };
        if (!ReferenceEquals(published, FontStreamCache.Publish(ref state, old, duplicate, sizeof(uint), byte.MaxValue)))
        {
            return false;
        }

        _ = FontStreamCache.Publish(ref state, old, other, sizeof(uint), byte.MaxValue);
        if (state.Entries is not [var newest, var earlier] || !ReferenceEquals(newest, other) || !ReferenceEquals(earlier, first))
        {
            return false;
        }

        var prior = state;
        _ = FontStreamCache.Publish(ref state, prior, new(key + 1, [key], [0]), 1, 1);
        return ReferenceEquals(state, prior);
    });

    /// <summary>Each returned value inflates to the original bytes; entry and byte limits evict oldest programs.</summary>
    [Test]
    public void CompressionAndEviction() => Gen.Byte.Sample(static value =>
    {
        const int threshold = 1024;
        var state = FontStreamCacheState.Empty;
        var input = new byte[threshold + value];
        input.AsSpan().Fill(value);
        var room = input.Length + input.Length;
        var first = FontStreamCache.GetOrCompress(ref state, input, 1, room);
        if (!ReferenceEquals(first, FontStreamCache.GetOrCompress(ref state, input, 1, room)))
        {
            return false;
        }

        using var source = new MemoryStream(first);
        using var stream = new ZLibStream(source, CompressionMode.Decompress);
        var plain = new byte[input.Length];
        stream.ReadExactly(plain);
        if (!plain.SequenceEqual(input))
        {
            return false;
        }

        input[0] = (byte)~value;
        _ = FontStreamCache.GetOrCompress(ref state, input, sizeof(uint), room);
        input[^1] = (byte)~value;
        _ = FontStreamCache.GetOrCompress(ref state, input, 1, room);
        return state.Entries is [var entry] && entry.Source.SequenceEqual(input) && !ReferenceEquals(entry.Source, input);
    });
}
