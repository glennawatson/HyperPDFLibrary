// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks CFF index offsets before, within and after the data.</summary>
public sealed class CffIndexFuzzTests
{
    /// <summary>Every intermediate offset must start after the offset table, increase monotonically and end inside the data.</summary>
    [Test]
    public void IntermediateOffsetsBoundEachItem() => Gen.Byte.Sample(static seed =>
    {
        byte[] data = [0, 0x03, 1, 1, 1, 1, 0x02, seed];
        var index = CffIndex.Read(data, 0, out _);
        data[0x04] = 0;
        if (!FuzzInputs.RejectsFormat(() => index.Get(data, 1)))
        {
            return false;
        }

        data[0x04] = 0x02;
        if (!FuzzInputs.RejectsFormat(() => index.Get(data, 1)))
        {
            return false;
        }

        data[0x05] = 0x03;
        return FuzzInputs.RejectsFormat(() => index.Get(data, 1));
    });

    /// <summary>Nonempty objects round trip independently of their position in the font.</summary>
    [Test]
    public void ObjectsAreOneBasedAndBounded() => Gen.Select(Gen.Byte.Array[0, byte.MaxValue - 1], Gen.Byte).Sample(static (value, padding) =>
    {
        const int offsetSize = 1;
        byte[] data = [.. new byte[padding], 0, 1, offsetSize, 1, (byte)(value.Length + 1), .. value];
        var index = CffIndex.Read(data, padding, out var end);
        return end == data.Length && index.Get(data, 0).SequenceEqual(value) && index.Get(data, 1).IsEmpty && index.Get(data, -1).IsEmpty
            && FuzzInputs.RejectsFormat(() => CffIndex.Read(data, -1, out _)) && FuzzInputs.RejectsFormat(() => CffIndex.Read(data, data.Length, out _));
    });
}
