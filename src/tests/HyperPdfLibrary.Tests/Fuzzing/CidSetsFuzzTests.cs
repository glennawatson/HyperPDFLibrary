// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the ordering and padding of CID membership bits.</summary>
public sealed class CidSetsFuzzTests
{
    /// <summary>The dense set and its explicit list agree for positive counts; an empty explicit list still includes CID zero.</summary>
    [Test]
    public void DenseAndSparseBitmapsUseMostSignificantBitFirst() => FuzzInputs.Bytes.Sample(static bytes =>
    {
        var cids = bytes.Select(static b => (int)b).Distinct().Order().ToArray();
        var bitmap = CidSets.FromCids(cids);
        for (var index = 0; index < bitmap.Length * 0x08; index++)
        {
            if (((bitmap[index / 0x08] & (0x80 >> (index % 0x08))) != 0) != (index == 0 || cids.Contains(index)))
            {
                return false;
            }
        }

        var count = bytes.Length + 1;
        return CidSets.FromCids([]) is [0x80] && CidSets.FromCount(0).Length == 0
            && CidSets.FromCount(count).SequenceEqual(CidSets.FromCids(Enumerable.Range(0, count).ToArray()));
    });
}
