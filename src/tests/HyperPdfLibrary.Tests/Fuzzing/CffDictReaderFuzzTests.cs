// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the integer and nibble-real representations of CFF dictionary operands.</summary>
public sealed class CffDictReaderFuzzTests
{
    /// <summary>All integer widths, including reserved bytes, leave the next entry at its operator.</summary>
    [Test]
    public void IntegerOperandsEndAtOperator() => Gen.Select(Gen.Int, Gen.Byte).Sample(static (integer, digit) =>
    {
        const int bias = 108;
        const int shortBias = 139;
        const int formats = 9;
        var full = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(full, integer);
        var small = Math.Clamp(digit, (byte)0x20, (byte)0xF6);
        byte[] bytes = [0x1D, .. full, 0x1C, full[^sizeof(short)], full[^1], small, 0xF7, digit, 0xFB, digit, 0x1B, 0xFF, 0x8B, 0x8C, 0x8D, 0x0C, digit, 1];
        var reader = new CffDictReader(bytes, stackalloc double[formats]);
        return reader.TryRead(out var op) && op == ((CffDictReader.Escape << CffDictReader.EscapeShift) | digit) && reader.Count == formats
            && reader.GetInt(0) == integer && reader.GetInt(1) == (short)integer && reader.GetInt(0x02) == small - shortBias
            && reader.GetInt(0x03) == bias + digit && reader.GetInt(0x04) == -bias - digit && reader.GetInt(0x05) == 0 && reader.GetInt(0x06) == 0
            && reader.GetInt(formats) == 0 && reader.Get(-1) is 0 && reader.TryRead(out op) && op == 1 && reader.Count == 0 && !reader.TryRead(out _);
    });

    /// <summary>Decimal points, signs, exponents, reserved nibbles and either terminator position parse independently.</summary>
    [Test]
    public void RealOperandsPreserveDecimalValue() => Gen.Int[0, 0x09].Sample(static digit =>
    {
        const double half = 0.5;
        const double radix = 10;
        const double tolerance = 1e-12;
        return Read([0x1E, (byte)(0xE0 | digit), 0xA5, 0xFF, 1]) + digit + half is 0
            && Read([0x1E, (byte)((digit << 0x04) | 0xB), 0x1F, 1]) - (digit * radix) is 0
            && Math.Abs(Read([0x1E, (byte)((digit << 0x04) | 0xC), 0x1F, 1]) - (digit / radix)) < tolerance
            && Read([0x1E, (byte)(0xD0 | digit), 0xFF, 1]) - digit is 0 && Read([0x1E, 0xFF, 1]) is 0;
    });

    /// <summary>An overlong real must consume through its terminator, not interpret remaining digits as operators.</summary>
    [Test]
    public void LongRealKeepsFollowingOperator() => Gen.Byte.Sample(static extra =>
    {
        var digits = Enumerable.Repeat((byte)0x00, byte.MaxValue + extra);
        byte[] bytes = [0x1E, .. digits, 0x1F, 0x11];
        var reader = new CffDictReader(bytes, stackalloc double[1]);
        return reader.TryRead(out var op) && op == 0x11 && reader.Count == 1 && !reader.TryRead(out _);
    });

    /// <summary>Reads the operand belonging to the first dictionary operator.</summary>
    /// <param name="bytes">A DICT containing a real number.</param>
    /// <returns>The first operand or NaN if the entry did not finish.</returns>
    private static double Read(byte[] bytes)
    {
        var reader = new CffDictReader(bytes, stackalloc double[1]);
        return reader.TryRead(out _) ? reader.Get(0) : double.NaN;
    }
}
