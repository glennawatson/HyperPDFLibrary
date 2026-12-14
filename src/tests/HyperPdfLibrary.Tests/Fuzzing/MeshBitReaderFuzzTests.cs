// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Shadings;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares packed shading fields with a one-bit-at-a-time reader.</summary>
public sealed class MeshBitReaderFuzzTests
{
    /// <summary>The number of bits in a byte.</summary>
    private const int Bits = 8;

    /// <summary>Fields may begin at any bit, span bytes or finish beyond the end of the stream.</summary>
    [Test]
    public void ReadsMatchBitSequence() => Gen.Select(Gen.Byte.Array[0, sizeof(ulong) + sizeof(uint)], Gen.Byte).Sample(static (data, start) =>
    {
        var initial = start % Bits;
        for (var width = 0; width <= sizeof(uint) * Bits; width++)
        {
            var reader = new MeshBitReader(data);
            reader.Skip(initial);
            uint expected = 0;
            for (var bit = initial; bit < initial + width; bit++)
            {
                var index = bit / Bits;
                var next = index < data.Length ? (data[index] >> (Bits - 1 - (bit % Bits))) & 1 : 0;
                expected = (expected << 1) | (uint)next;
            }

            if (reader.Read(width) != expected || reader.Read(-1) != 0 || reader.Read((sizeof(uint) * Bits) + 1) != 0
                || reader.Remaining != (data.Length * Bits) - initial - width)
            {
                return false;
            }

            reader.Align();
            var nextByte = (initial + width + Bits - 1) / Bits;
            if (reader.Read(Bits) != (nextByte < data.Length ? data[nextByte] : 0))
            {
                return false;
            }

            reader.Skip(((long)int.MaxValue + 1) * Bits);
            if (reader.Read(Bits) != 0)
            {
                return false;
            }
        }

        return true;
    });
}
