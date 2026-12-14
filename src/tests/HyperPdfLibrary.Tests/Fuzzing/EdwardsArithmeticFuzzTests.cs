// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks scalar multiplication against the Edwards group identity and group addition on both curves.</summary>
public sealed class EdwardsArithmeticFuzzTests
{
    /// <summary>The number of sampled scalar sums.</summary>
    private const int Samples = 12;

    /// <summary>Zero times the base point gives the identity and adding a base point increments the scalar.</summary>
    [Test]
    public void MultiplicationAgreesWithAddition() =>
        Gen.Byte.Sample(
            static scalar =>
            {
                foreach (var curve in new[] { EdwardsCurve.Ed25519, EdwardsCurve.Ed448 })
                {
                    var length = EdwardsPoint.Length(curve.Field.Limbs);
                    var identity = new ulong[length];
                    var point = new ulong[length];
                    var sum = new ulong[length];
                    var incremented = new ulong[length];
                    EdwardsArithmetic.Multiply(curve, curve.BasePoint, [0], identity);
                    EdwardsArithmetic.Multiply(curve, curve.BasePoint, [scalar], point);
                    EdwardsArithmetic.Add(curve, identity, point, sum);
                    if (!EdwardsArithmetic.Equal(curve, point, sum))
                    {
                        return false;
                    }

                    EdwardsArithmetic.Multiply(curve, curve.BasePoint, [(ulong)scalar + 1], incremented);
                    EdwardsArithmetic.Add(curve, curve.BasePoint, point, sum);
                    if (!EdwardsArithmetic.Equal(curve, incremented, sum) || EdwardsArithmetic.Equal(curve, incremented, identity))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>The x coordinate at y = 1 is zero and only its even encoding is valid.</summary>
    [Test]
    public void ZeroCoordinateHasNoOddEncoding() =>
        Gen.Bool.Sample(static odd =>
        {
            foreach (var curve in new[] { EdwardsCurve.Ed25519, EdwardsCurve.Ed448 })
            {
                var x = new ulong[curve.Field.Limbs];
                if (EdwardsArithmetic.TryRecoverX(curve, curve.Field.One, odd, x) == odd || !EdwardsLimbs.IsZero(x))
                {
                    return false;
                }
            }

            return true;
        });
}
