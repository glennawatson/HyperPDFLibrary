// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks big-endian integers, bounded offsets and ranges against generated font bytes.</summary>
public sealed class FontBytesFuzzTests
{
    /// <summary>The denominator of a signed 2.14 value.</summary>
    private const int Fraction = 1 << 0x0E;

    /// <summary>Incomplete integers read as zero, while complete values retain their magnitude and sign.</summary>
    [Test]
    public void IntegersAtBoundaries() => Gen.UInt.Sample(static bits =>
    {
        var bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, bits);
        for (var i = -1; i <= bytes.Length; i++)
        {
            var octet = i >= 0 && i < bytes.Length ? bytes[i] : 0;
            var word = i >= 0 && i <= bytes.Length - sizeof(ushort) ? (octet * 0x100) + bytes[i + 1] : 0;
            var dword = i == 0 ? bits : 0;
            if (FontBytes.U8(bytes, i) != octet || FontBytes.S8(bytes, i) != (sbyte)octet || FontBytes.U16(bytes, i) != word
                || FontBytes.S16(bytes, i) != (short)word || FontBytes.U32(bytes, i) != dword || FontBytes.Offset32(bytes, i) != Math.Min(dword, int.MaxValue)
                || !FuzzInputs.Near(FontBytes.F2Dot14(bytes, i), (short)word / (float)Fraction))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Strict range reads reject each invalid boundary; a clamped range returns only available bytes.</summary>
    [Test]
    public void RangesStayInsideData() => Gen.Select(Gen.Byte.Array[1, byte.MaxValue], Gen.Byte).Sample(static (data, seed) =>
    {
        var offset = seed % data.Length;
        var available = data.Length - offset;
        var range = TableRange.Clamp(offset, long.MaxValue, data.Length);
        return !range.IsEmpty && range.Of(data).SequenceEqual(data.AsSpan(offset)) && range.Length == available && range.Offset == offset
            && TableRange.Clamp(-1, available, data.Length).IsEmpty && TableRange.Clamp(data.Length, 1, data.Length).IsEmpty
            && TableRange.Clamp(offset, 0, data.Length).IsEmpty && FontBytes.AddOffset(data, offset, (uint)available) == data.Length
            && FuzzInputs.RejectsFormat(() => FontBytes.AddOffset(data, -1, 0))
            && FuzzInputs.RejectsFormat(() => FontBytes.AddOffset(data, data.Length + 1, 0))
            && FuzzInputs.RejectsFormat(() => FontBytes.AddOffset(data, offset, uint.MaxValue))
            && FuzzInputs.RejectsFormat(() => FontBytes.Slice(data, -1, 0))
            && FuzzInputs.RejectsFormat(() => FontBytes.Slice(data, offset, -1))
            && FuzzInputs.RejectsFormat(() => FontBytes.Slice(data, data.Length + 1, 0))
            && FuzzInputs.RejectsFormat(() => FontBytes.Slice(data, offset, available + 1));
    });
}
