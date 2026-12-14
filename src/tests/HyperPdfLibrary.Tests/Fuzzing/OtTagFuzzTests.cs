// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks big-endian tags with short or non-ASCII spellings.</summary>
public sealed class OtTagFuzzTests
{
    /// <summary>Short and overlong names use exactly four characters, replacing non-ASCII letters with spaces.</summary>
    [Test]
    public void TagsOccupyFourBytes() => Gen.Byte.Sample(static seed =>
    {
        var text = $"a{(char)(0x80 + seed)}";
        return OtTag.Of(text) == BinaryPrimitives.ReadUInt32BigEndian("a   "u8)
            && OtTag.Of($"{text}bcd") == BinaryPrimitives.ReadUInt32BigEndian("a bc"u8);
    });
}
