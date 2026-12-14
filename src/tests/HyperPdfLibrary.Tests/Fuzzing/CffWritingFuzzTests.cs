// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the compact font writer's index counts, offset widths and entry bytes.</summary>
public sealed class CffWritingFuzzTests
{
    /// <summary>Offsets grow only when the previous width cannot represent the end, and empty objects retain their index entries.</summary>
    [Test]
    public void IndexOffsetsAreMinimal() => FuzzInputs.Bytes.Sample(static bytes =>
    {
        var encoded = CffWriting.Index([[], bytes, []]);
        var index = CffIndex.Read(encoded, 0, out var end);
        for (var width = 1; width < sizeof(uint); width++)
        {
            var limit = (1 << (width * 0x08)) - 1;
            if (CffWriting.OffsetSize(limit) != width || CffWriting.OffsetSize(limit + 1) != width + 1)
            {
                return false;
            }
        }

        return CffWriting.Index([]) is [0, 0] && end == encoded.Length && index.Count == 0x03
            && index.Get(encoded, 0).IsEmpty && index.Get(encoded, 1).SequenceEqual(bytes) && index.Get(encoded, sizeof(ushort)).IsEmpty;
    });
}
