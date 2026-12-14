// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that cache identity reflects a set of ink names rather than their order or spelling as a joined string.</summary>
public sealed class PdfRenderCacheKeyFuzzTests
{
    /// <summary>Permutations and repeated names share keys; a single name containing the separator is a different ink.</summary>
    [Test]
    public void KeysDistinguishInkSets() => Gen.OneOf("C", "K", "Spot\\", "M\n", "Y:").Array[1, FuzzInputs.MaximumTokens].Sample(static names =>
    {
        var all = names.Concat(names).Append(string.Empty).ToArray();
        var expected = names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var clean = PdfRenderCacheKey.Normalize(all);
        var left = names[0];
        var set = PdfRenderCacheKey.Normalize([left, "Z"]);
        var embedded = PdfRenderCacheKey.Normalize([string.Join('\n', set)]);
        return PdfRenderCacheKey.Normalize([]).Length == 0 && PdfRenderCacheKey.Join([]).Length == 0
            && clean.SequenceEqual(expected) && PdfRenderCacheKey.Join(clean) == PdfRenderCacheKey.Join(expected)
            && PdfRenderCacheKey.Join(set) != PdfRenderCacheKey.Join(embedded);
    });
}
