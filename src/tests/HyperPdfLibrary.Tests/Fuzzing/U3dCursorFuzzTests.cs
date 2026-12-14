// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks primitive field reads and byte skipping without narrowing the requested offset.</summary>
public sealed class U3dCursorFuzzTests
{
    /// <summary>An out-of-range skip leaves the position unchanged and every later read reports failure.</summary>
    [Test]
    public void SkipsOnlyBytesWithinTheBlock() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            foreach (var amount in new long[] { long.MinValue, -1, 0, bytes.Length, bytes.LongLength + 1, long.MaxValue })
            {
                var cursor = new U3dCursor(bytes);
                var expected = amount >= 0 && amount <= bytes.LongLength;
                if (cursor.Skip(amount) != expected || cursor.Position != (expected ? amount : 0) || cursor.Failed == expected)
                {
                    return false;
                }

                if (!expected && (cursor.ReadU32() != 0 || cursor.ReadI16() != 0 || cursor.ReadU64() != 0 || cursor.ReadF64() != 0 || cursor.ReadString().Length != 0))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Little-endian numbers and length-prefixed UTF-8 strings round-trip without consuming adjacent fields.</summary>
    [Test]
    public void ReadsAdjacentFields() =>
        Gen.Select(Gen.Short, Gen.UInt, Gen.Byte).Sample(static (small, wide, count) =>
        {
            var text = new string('ß', count);
            var bytes = new U3dValueWriter(true).U16(unchecked((ushort)small)).U32(wide).F64(wide).String(text).ToArray();
            var cursor = new U3dCursor(bytes);
            var cut = new U3dCursor(bytes.AsSpan(0, bytes.Length - 1));
            _ = cut.Skip(sizeof(short) + sizeof(uint) + sizeof(double));
            return cursor.ReadI16() == small && cursor.ReadU32() == wide && BitConverter.DoubleToUInt64Bits(cursor.ReadF64()) == BitConverter.DoubleToUInt64Bits(wide)
                && cursor.ReadString() == text && cursor.Remaining == 0 && !cursor.Failed && cut.ReadString().Length == 0 && cut.Failed;
        });
}
