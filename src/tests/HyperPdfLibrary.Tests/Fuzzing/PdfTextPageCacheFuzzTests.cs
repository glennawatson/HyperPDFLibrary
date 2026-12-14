// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the page cache against a list ordered by the most recent lookup.</summary>
public sealed class PdfTextPageCacheFuzzTests
{
    /// <summary>The upper bound for small cache sizes.</summary>
    private const int Capacity = 5;

    /// <summary>Both page count and character budgets evict from the cold end of the list.</summary>
    [Test]
    public void EvictionMatchesRecency() => Gen.Select(Gen.Int[1, Capacity], Gen.Bool, FuzzInputs.Bytes).Sample(static (capacity, fixedSize, lookups) =>
    {
        using var document = TextTestDocument.Open(TextTestDocument.Create("BT /F1 10 Tf (a) Tj ET").ToBytes());
        var page = PdfDocumentText.GetTextPage(document, 0);
        var cache = fixedSize ? new PdfTextPageCache(capacity) : new PdfTextPageCache(1, Capacity, capacity);
        var recent = new List<int>();
        foreach (var value in lookups)
        {
            var key = value % (Capacity + 1);
            var expectedHit = recent.Remove(key);
            if ((cache.TryGet(key) is not null) != expectedHit)
            {
                return false;
            }

            var actual = cache.GetOrAdd(key, page, static (_, p) => p);
            recent.Add(key);
            if (recent.Count > capacity)
            {
                recent.RemoveAt(0);
            }

            if (!ReferenceEquals(page, actual))
            {
                return false;
            }
        }

        cache.Clear();
        return recent.TrueForAll(key => cache.TryGet(key) is null);
    });

    /// <summary>A competing build installed before the original builder returns wins even if the original result differs.</summary>
    [Test]
    public void FirstStoredPageWins() => Gen.Int.Sample(static key =>
    {
        using var document = TextTestDocument.Open(TextTestDocument.Create("BT /F1 10 Tf (a) Tj ET").ToBytes());
        var winner = PdfDocumentText.GetTextPage(document, 0);
        var other = PdfDocumentText.ExtractText(document, 0);
        var cache = new PdfTextPageCache(1);
        var actual = cache.GetOrAdd(key, winner, (index, first) =>
        {
            _ = cache.GetOrAdd(index, first, static (_, p) => p);
            return other;
        });
        return !ReferenceEquals(other, winner) && ReferenceEquals(actual, winner) && ReferenceEquals(cache.TryGet(key), winner);
    });
}
