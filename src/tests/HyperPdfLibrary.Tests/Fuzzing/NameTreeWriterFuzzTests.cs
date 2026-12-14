// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the order and ranges of name-tree leaves on either side of the splitting threshold.</summary>
public sealed class NameTreeWriterFuzzTests
{
    /// <summary>The number of entries that fit in one leaf.</summary>
    private const int LeafSize = 64;

    /// <summary>A root has no limits. Each child names exactly its first and last keys, and all destinations retain their pages.</summary>
    [Test]
    public void LeavesPartitionTheOrderedNames() =>
        Gen.Select(Gen.OneOf(0, 1, LeafSize, LeafSize + 1, byte.MaxValue), Gen.Byte).Sample(static (count, suffix) =>
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(new(null));
            var destinations = new Dictionary<string, DestinationPoint>(StringComparer.Ordinal);
            for (var i = count; i > 0; i--)
            {
                destinations.Add($"猫{suffix}-{i:D3}", new(1, i, suffix));
            }

            var rootId = NameTreeWriter.Write(builder, destinations, [page]);
            var trees = new PdfDictionary(null);
            trees.Set(KnownName.Dests, PdfValue.FromReference(rootId));
            builder.CatalogEntries.Set(KnownName.Names, PdfValue.FromDictionary(trees));
            using var store = StoreOpening.Open(builder.ToArray(), null);
            var root = StoreReading.GetDictionary(store, rootId)!;
            var kids = root.GetArray(KnownName.Kids);
            var leaves = kids?.Count ?? 1;
            var result = new List<string>();
            for (var i = 0; i < leaves; i++)
            {
                var leaf = kids is null ? root : kids.GetDictionary(i)!;
                var names = leaf.GetArray(KnownName.Names)!;
                var limits = leaf.GetArray(KnownName.Limits);
                const int Pair = 2;
                if (kids is not null && (limits is null || !limits.Get(0).AsStringBytes().SequenceEqual(names.Get(0).AsStringBytes())
                    || !limits.Get(1).AsStringBytes().SequenceEqual(names.Get(names.Count - Pair).AsStringBytes())))
                {
                    return false;
                }

                for (var key = 0; key < names.Count; key += Pair)
                {
                    result.Add(Encoding.UTF8.GetString(names.Get(key).AsStringBytes()));
                    if (names.GetArray(key + 1)!.GetRaw(0).AsReference() != page)
                    {
                        return false;
                    }
                }
            }

            return !root.ContainsKey(KnownName.Limits) && (kids is null) == (count <= LeafSize) && result.SequenceEqual(destinations.Keys.Order(StringComparer.Ordinal));
        });
}
