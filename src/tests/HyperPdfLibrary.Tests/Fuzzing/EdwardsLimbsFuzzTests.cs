// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Uses arbitrary precision integers as an independent oracle for the little-endian scalar arithmetic.</summary>
public sealed class EdwardsLimbsFuzzTests
{
    /// <summary>The byte and word length boundary used by the decoder.</summary>
    private const int MaximumBytes = (EdwardsField.MaxLimbs + 1) * sizeof(ulong);

    /// <summary>The width of a limb in bits.</summary>
    private const int WordBits = 64;

    /// <summary>Reading a scalar rejects unsupported lengths and nonzero high bits without truncating an accepted value.</summary>
    [Test]
    public void UnsignedReaderMatchesInteger() =>
        Gen.Byte.Array[0, MaximumBytes + 1].Sample(static bytes =>
        {
            var value = new BigInteger(bytes, true);
            for (var length = 0; length <= EdwardsField.MaxLimbs + 1; length++)
            {
                var limbs = new ulong[length];
                var fits = bytes.Length <= MaximumBytes && value.GetBitLength() <= length * WordBits;
                if (EdwardsLimbs.TryRead(bytes, limbs) != fits || (fits && AsInteger(limbs) != value))
                {
                    return false;
                }
            }

            return !EdwardsLimbs.TryRead(new byte[MaximumBytes + 1], []) && !EdwardsLimbs.TryRead([1], []);
        });

    /// <summary>Ordering, carries, borrows and leading bit positions match integer operations, including exact equality.</summary>
    [Test]
    public void ArithmeticMatchesIntegers() =>
        Gen.Select(Gen.ULong, Gen.ULong).Sample(static (lo, hi) =>
        {
            ulong[] left = [lo, hi];
            ulong[][] others = [left, [0, 0], [ulong.MaxValue, ulong.MaxValue], [hi, lo]];
            var x = AsInteger(left);
            var size = BigInteger.One << (left.Length * WordBits);
            foreach (var right in others)
            {
                var y = AsInteger(right);
                var result = new ulong[left.Length];
                var carry = EdwardsLimbs.Add(result, left, right);
                if (AsInteger(result) + (carry * size) != x + y)
                {
                    return false;
                }

                var borrow = EdwardsLimbs.Subtract(result, left, right);
                if (AsInteger(result) - (borrow * size) != x - y || EdwardsLimbs.Compare(left, right) != x.CompareTo(y))
                {
                    return false;
                }
            }

            return EdwardsLimbs.IsZero(left) == x.IsZero && EdwardsLimbs.IsZero([0])
                && EdwardsLimbs.TopBit(left) == x.GetBitLength() - 1 && EdwardsLimbs.TopBit([0]) == -1;
        });

    /// <summary>The remainder of a byte string fits a nonzero modulus and matches integer division.</summary>
    [Test]
    public void ReductionMatchesRemainder() =>
        Gen.Select(Gen.Byte.Array[0, MaximumBytes], Gen.UInt[1, uint.MaxValue]).Sample(static (bytes, order) =>
        {
            ulong[] result = [0];
            EdwardsLimbs.Reduce(bytes, [order], result);
            return result[0] == new BigInteger(bytes, true) % order;
        });

    /// <summary>Reads limbs without assuming that the host machine stores integers in little-endian order.</summary>
    /// <param name="limbs">The least significant word first.</param>
    /// <returns>The integer.</returns>
    private static BigInteger AsInteger(ulong[] limbs)
    {
        var number = BigInteger.Zero;
        for (var i = limbs.Length - 1; i >= 0; i--)
        {
            number = (number << WordBits) + limbs[i];
        }

        return number;
    }
}
