// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks LEB128 integer boundaries, zigzag sign and packed byte range validation.</summary>
public sealed class PackedDataReaderFuzzTests
{
    /// <summary>Every unsigned value survives packing; reading the same bits as zigzag recovers the signed value.</summary>
    [Test]
    public void ArbitraryUnsignedAndSignedValues() => Gen.Select(Gen.UInt, Gen.Byte).Sample(static (value, tail) =>
    {
        var raw = value;
        var data = new List<byte>();
        while (raw >= 0x80)
        {
            data.Add((byte)(0x80 | (raw & 0x7F)));
            raw >>= 0x07;
        }

        data.Add((byte)raw);
        byte[] encoded = [.. data, .. data, tail];
        var reader = new PackedDataReader(encoded);
        var expected = (int)(value >> 1) ^ -(int)(value & 1);
        return reader.ReadNumber() == value && reader.ReadSigned() == expected && reader.Remaining == 1
            && reader.ReadBytes(0).IsEmpty && reader.ReadBytes(1).SequenceEqual([tail]) && reader.Remaining == 0;
    });

    /// <summary>An unterminated or overflowing number cannot borrow its missing bits from a later field.</summary>
    [Test]
    public void UnterminatedAndOversizeFieldsFail() => Gen.Byte.Sample(static seed =>
    {
        byte[][] invalid = [[], [0x80], [0x80, 0x80, 0x80, 0x80, (byte)(0x10 | seed)], [0x80, 0x80, 0x80, 0x80, 0x80]];
        foreach (var bytes in invalid)
        {
            try
            {
                _ = new PackedDataReader(bytes).ReadNumber();
                return false;
            }
            catch (PdfException)
            {
                // The packed resource ends or exceeds an unsigned integer before producing a value.
            }
        }

        foreach (var count in new[] { -1, seed + 1 })
        {
            try
            {
                _ = new PackedDataReader([]).ReadBytes(count);
                return false;
            }
            catch (PdfException)
            {
                // Byte slices never extend before or beyond the resource.
            }
        }

        return true;
    });
}
