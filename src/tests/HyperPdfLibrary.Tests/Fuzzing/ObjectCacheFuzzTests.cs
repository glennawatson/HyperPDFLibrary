// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks inline and overflow entries, including failed loads and overlapping factories.</summary>
public sealed class ObjectCacheFuzzTests
{
    /// <summary>The number of different stored keys.</summary>
    private const int KeyCount = 3;

    /// <summary>The winning factory supplies the cached result until the next clear.</summary>
    [Test]
    public void ReadsShareOneResultPerKeyAndGeneration() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (key, failed) =>
    {
        ObjectCache<int, object>? slot = null;
        LazyCaches.Clear(ref slot);
        var cache = LazyCaches.Get(ref slot);
        if (cache.Count != 0)
        {
            return false;
        }

        var winner = failed ? null : new object();
        var losing = new object();
        var result = cache.GetOrCreate(key, losing, (id, value) =>
        {
            _ = cache.GetOrCreate(id, winner, static (_, chosen) => chosen);
            return value;
        });
        _ = cache.GetOrCreate(key + 1, losing, static (_, chosen) => chosen);
        _ = cache.GetOrCreate(key - 1, losing, static (_, chosen) => chosen);
        if (cache.Count != KeyCount || result != winner || cache.GetOrCreate(key, losing, static (_, _) => throw new InvalidOperationException()) != winner
            || cache.GetOrCreate(key + 1, losing, static (_, _) => throw new InvalidOperationException()) != losing || LazyCaches.Get(ref slot) != cache)
        {
            return false;
        }

        _ = cache.GetOrCreate(int.MaxValue, winner, (_, chosen) =>
        {
            LazyCaches.Clear(ref slot);
            return chosen;
        });
        return cache.Count == 0;
    });
}
