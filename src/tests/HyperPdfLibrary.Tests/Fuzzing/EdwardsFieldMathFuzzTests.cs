// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both square-root algorithms against an exhaustive search in small prime fields.</summary>
public sealed class EdwardsFieldMathFuzzTests
{
    /// <summary>A small prime congruent to three modulo four.</summary>
    private const int FirstPrime = 11;

    /// <summary>A small prime congruent to five modulo eight.</summary>
    private const int SecondPrime = 13;

    /// <summary>Every reported root squares to the input, and an unavailable root has no representative in the field.</summary>
    [Test]
    public void RootsMatchAllResidues() =>
        Gen.OneOf(FirstPrime, SecondPrime).Sample(static prime =>
        {
            var field = EdwardsField.Create(prime);
            var roots = new bool[prime];
            for (var candidate = 0; candidate < prime; candidate++)
            {
                roots[candidate * candidate % prime] = true;
            }

            var result = new ulong[field.Limbs];
            for (var n = 0; n < prime; n++)
            {
                var value = EdwardsField.ToMontgomeryLimbs(n, prime);
                var found = EdwardsFieldMath.TrySquareRoot(field, value, result);
                if (found != roots[n])
                {
                    return false;
                }

                if (!found)
                {
                    continue;
                }

                EdwardsFieldMath.FromMontgomery(field, result, result);
                if (result[0] * result[0] % (uint)prime != (uint)n)
                {
                    return false;
                }
            }

            return true;
        });
}
