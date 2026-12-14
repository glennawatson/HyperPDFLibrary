// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks byte offsets and rental lifetimes for variable-width and fixed-width character codes.</summary>
public sealed class FormCodesFuzzTests
{
    /// <summary>The first capacity larger than the form buffer pool retains.</summary>
    private const int Oversized = 16_385;

    /// <summary>A slice contains the right big-endian code regardless of how many bytes its neighbours use.</summary>
    [Test]
    public void VariableAndFixedCodesKeepTheirBoundaries() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (first, second, wide) =>
        {
            const int pair = 2;
            const int bits = 8;
            using var codes = FormCodes.Rent(null);
            foreach (var unit in new[] { 0, 1, pair })
            {
                codes.Begin(pair, unit);
                var length = unit == pair || (unit == 0 && wide) ? pair : 1;
                var next = unit == pair || (unit == 0 && !wide) ? pair : 1;
                codes.Set(0, new((first << bits) | second, length), first, FormCodes.Ordinary);
                codes.Set(1, new((second << bits) | first, next), second, FormCodes.Space);
                if (!codes.Slice(0, 1).SequenceEqual(length == 1 ? [second] : new[] { first, second })
                    || !codes.Slice(1, 1).SequenceEqual(next == 1 ? [first] : new[] { second, first })
                    || Math.Abs(codes.Measure(0, pair) - (first + second)) > 0 || codes.TrimmedLength(0, pair) != 1)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Only one idle instance can fill a slot, and returning the same instance twice does not fill a second slot.</summary>
    [Test]
    public void PoolKeepsOnlyIdleSmallInstances() =>
        Gen.Bool.Sample(static large =>
        {
            var pool = new FormCodes?[1];
            var first = FormCodes.Rent(pool);
            var second = FormCodes.Rent(pool);
            first.Begin(large ? Oversized : 1, 1);
            first.Dispose();
            second.Dispose();
            first.Dispose();
            using var reused = FormCodes.Rent(pool);
            return pool[0] is null && ReferenceEquals(reused, large ? second : first);
        });
}
