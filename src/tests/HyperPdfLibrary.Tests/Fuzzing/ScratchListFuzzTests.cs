// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that pooled shaping lists are cleared and oversized buffers do not displace a reusable list.</summary>
public sealed class ScratchListFuzzTests
{
    /// <summary>An overlapping rental starts empty and an oversized return leaves the original list available.</summary>
    [Test]
    public void LargeReturnPreservesTheIdleList() => Gen.Byte.Sample(static seed =>
    {
        const int capacityLimit = 4096;
        List<byte>? slot = null;
        var small = ScratchList<byte>.Rent(ref slot, seed);
        var large = ScratchList<byte>.Rent(ref slot, capacityLimit + seed + 1);
        small.Add(seed);
        large.Add(seed);
        ScratchList<byte>.Return(ref slot, small);
        ScratchList<byte>.Return(ref slot, large);
        var reused = ScratchList<byte>.Rent(ref slot, 0);
        return reused.Count == 0 && ReferenceEquals(reused, small) && slot is null;
    });
}
