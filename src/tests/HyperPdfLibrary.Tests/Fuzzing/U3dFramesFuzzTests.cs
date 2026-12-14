// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a block ends only after all declared data and metadata bytes.</summary>
public sealed class U3dFramesFuzzTests
{
    /// <summary>The three 32-bit words making up a block header.</summary>
    private const int HeaderBytes = 12;

    /// <summary>The largest section checked at every possible truncation.</summary>
    private const int MaxSection = 16;

    /// <summary>A frame may omit its final padding but not padding separating two sections.</summary>
    [Test]
    public void RequiresCompleteMetadataAfterAlignedData() =>
        Gen.Select(Gen.Byte.Array[0, MaxSection], Gen.Byte.Array[0, MaxSection], Gen.UInt).Sample(static (data, meta, type) =>
        {
            var bytes = U3dFileWriter.Block(type, data, meta);
            var paddedData = (data.Length + sizeof(uint) - 1) & -sizeof(uint);
            var required = HeaderBytes + (meta.Length == 0 ? data.Length : paddedData + meta.Length);
            for (var length = 0; length <= bytes.Length; length++)
            {
                var at = 0;
                var block = U3dFrames.Next(bytes.AsMemory(0, length), ref at);
                if (block is { } complete)
                {
                    if (length < required || complete.Type != type || !complete.Data.Span.SequenceEqual(data) || !complete.Meta.Span.SequenceEqual(meta) || at != length)
                    {
                        return false;
                    }
                }
                else if (length >= required || at != 0)
                {
                    return false;
                }
            }

            return true;
        });
}
