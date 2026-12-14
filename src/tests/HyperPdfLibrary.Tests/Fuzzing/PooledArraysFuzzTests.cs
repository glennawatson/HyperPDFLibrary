// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that growing a full rental preserves the entire used prefix.</summary>
public sealed class PooledArraysFuzzTests
{
    /// <summary>The final free slot and the first growth past capacity preserve all previously written bytes.</summary>
    [Test]
    public void GrowthPreservesFullRental() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, clear) =>
        {
            byte[]? array = null;
            var first = PooledArrays.EnsureRoom(ref array, 0, clear);
            var count = first.Length;
            first.AsSpan().Fill(value);
            try
            {
                if (first != PooledArrays.EnsureRoom(ref array, count - 1, clear))
                {
                    return false;
                }

                var larger = PooledArrays.EnsureRoom(ref array, count, clear);
                return larger.Length > count && !larger.AsSpan(0, count).ContainsAnyExcept(value);
            }
            finally
            {
                PooledArrays.Return(ref array, count, clear);
                PooledArrays.Return(ref array, 0, clear);
            }
        });
}
