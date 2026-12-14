// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks decoded-stream retention against a list kept in recency order.</summary>
public sealed class ObjectStreamCacheFuzzTests
{
    /// <summary>The number of distinct stream IDs used by the model.</summary>
    private const int Streams = 8;

    /// <summary>The longest sequence of updates made with one cache.</summary>
    private const int MaxUpdates = 64;

    /// <summary>Reads promote their item, writes replace its byte cost, and trimming never drops the newest stream.</summary>
    [Test]
    public void CacheAgreesWithARecencyList() =>
        Gen.Select(Gen.Int[0, Streams], Gen.Int[0, MaxUpdates], Gen.Byte.Array[1, MaxUpdates]).Sample(static (limit, bytes, updates) =>
        {
            var cache = new ObjectStreamCache();
            cache.SetLimits(limit, bytes);
            var entries = new List<Entry>();
            foreach (var update in updates)
            {
                var id = update % Streams;
                var existing = entries.Find(entry => entry.Id == id);
                if (cache.TryGetValue(id, out var found) != (existing is not null) || found != existing?.Index)
                {
                    return false;
                }

                if (existing is not null)
                {
                    _ = entries.Remove(existing);
                }

                var item = ObjectStreamIndex.Read(new(new PdfDictionary(null), new byte[update / Streams]));
                cache.Add(id, item);
                entries.Add(new(id, item));
                while (entries.Count > 1 && (entries.Count > limit || entries.Sum(static entry => entry.Index.ByteSize) > bytes))
                {
                    entries.RemoveAt(0);
                }

                if (cache.Count != entries.Count || cache.Bytes != entries.Sum(static entry => entry.Index.ByteSize))
                {
                    return false;
                }
            }

            cache.SetLimits(1, 0);
            var kept = cache.Count == 1 && cache.TryGetValue(entries[^1].Id, out var latest) && latest == entries[^1].Index;
            cache.Clear();
            return kept && cache.Count == 0 && cache.Bytes == 0;
        });

    /// <summary>An entry in the reference list.</summary>
    /// <param name="Id">The stream's object number.</param>
    /// <param name="Index">The decoded stream.</param>
    private sealed record Entry(int Id, ObjectStreamIndex Index);
}
