// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks private dictionary lengths and local subroutine offsets in compact font subsets.</summary>
public sealed class CffLayoutFuzzTests
{
    /// <summary>When local subroutines are present their offset points to the first byte after the private dictionary.</summary>
    [Test]
    public void PrivateSubroutineOffsetEqualsDictionarySize() => FuzzInputs.Bytes.Sample(static bytes =>
    {
        var index = CffWriting.SingleIndex(bytes);
        var subrs = CffIndex.Read(index, 0, out _);
        foreach (var local in new[] { default, subrs })
        {
            byte[] prefix = [0x8B, 0x06];
            var dict = new CffFontDict([], prefix, local);
            var block = CffLayout.PrivateDict(dict);
            if (block.Length != CffLayout.PrivateSize(dict) || !block.AsSpan().StartsWith(prefix))
            {
                return false;
            }

            if (local.Count != 0)
            {
                var entry = CffDictScanner.Scan(block)[^1];
                if (entry.Operator != 0x13 || CffDictScanner.GetInt(block, entry, 0) != block.Length)
                {
                    return false;
                }
            }
            else if (!prefix.SequenceEqual(block))
            {
                return false;
            }
        }

        return true;
    });
}
