// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which pixel arrays can be retained by a renderer without a copy.</summary>
public sealed class PixelMemoryFuzzTests
{
    /// <summary>Zeroed and writable arrays agree on their length and pin threshold.</summary>
    [Test]
    public void ThresholdAndAllocationLengthAgree() => Gen.Byte.Sample(static seed =>
    {
        foreach (var length in new[] { (int)seed, PixelMemory.PinnedFrom - 1, PixelMemory.PinnedFrom, PixelMemory.PinnedFrom + seed })
        {
            var cleared = PixelMemory.Allocate(length, out var pinned);
            var output = PixelMemory.AllocateUninitialized(length, out var writablePinned);
            if (pinned != (length >= PixelMemory.PinnedFrom) || writablePinned != pinned || cleared.Length != length || output.Length != length || cleared.AsSpan().ContainsAnyExcept((byte)0))
            {
                return false;
            }

            output.AsSpan().Fill(seed);
            if (output.AsSpan().ContainsAnyExcept(seed))
            {
                return false;
            }
        }

        return true;
    });
}
