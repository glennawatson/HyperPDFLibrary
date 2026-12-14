// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks competing entries, clears and revision changes during appearance generation.</summary>
public sealed class GeneratedAppearanceCacheFuzzTests
{
    /// <summary>The first completed factory wins unless an edit or clear invalidated its entry.</summary>
    [Test]
    public void PublicationUsesRevisionAndClearGeneration() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (revision, value) =>
    {
        var cache = new GeneratedAppearanceCache();
        var key = new PdfDictionary(null);
        var first = new GeneratedAppearance(new(key, [value]), null, default);
        var later = new GeneratedAppearance(new(key, []), null, default);
        var winner = cache.GetOrCreate(key, revision, first, made =>
        {
            _ = cache.GetOrCreate(key, revision, later, static entry => entry);
            return made;
        });
        if (winner != later || cache.GetOrCreate(key, revision, first, static _ => throw new InvalidOperationException()) != later)
        {
            return false;
        }

        var stale = cache.GetOrCreate(key, revision - 1, first, static entry => entry);
        var afterEdit = cache.GetOrCreate(key, revision + 1, first, made =>
        {
            _ = cache.GetOrCreate(key, revision + 1 + 1, later, static entry => entry);
            return made;
        });
        cache.Clear();
        var afterClear = cache.GetOrCreate(key, revision + 1 + 1, first, made =>
        {
            cache.Clear();
            return made;
        });

        return stale == first && afterEdit == first && afterClear == first && cache.Count == 0;
    });
}
