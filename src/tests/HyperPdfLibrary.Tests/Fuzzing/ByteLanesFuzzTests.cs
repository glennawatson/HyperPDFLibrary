// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Intrinsics;
using CsCheck;
using HyperPdfLibrary.Compat;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the order of the duplicated vector lanes.</summary>
public sealed class ByteLanesFuzzTests
{
    /// <summary>Joining the two halves gives two copies of each source byte side by side.</summary>
    [Test]
    public void RepeatMatchesScalarExpansion() =>
        Gen.Byte.Array[Vector128<byte>.Count].Sample(static bytes =>
        {
            var lanes = Vector128.Create(bytes);
            var expanded = Vector256.Create(ByteLanes.RepeatLower(lanes), ByteLanes.RepeatUpper(lanes));
            for (var i = 0; i < Vector256<byte>.Count; i++)
            {
                if (expanded[i] != bytes[i >> 1])
                {
                    return false;
                }
            }

            return true;
        });
}
