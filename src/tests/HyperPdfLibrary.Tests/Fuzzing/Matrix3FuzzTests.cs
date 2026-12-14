// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks colour matrix storage order, multiplication, inversion and singular matrices.</summary>
public sealed class Matrix3FuzzTests
{
    /// <summary>Integer shears preserve each component exactly when followed by their inverse.</summary>
    [Test]
    public void InversesUndoShears() => Gen.Select(Gen.SByte, Gen.SByte, Gen.SByte).Sample(static (x, y, z) =>
    {
        var matrix = Matrix3.FromColumns([1, 0, 0, x, 1, 0, y, z, 1]);
        var transformed = matrix.Transform(x, y, z);
        var restored = matrix.Inverse().Transform(transformed.X, transformed.Y, transformed.Z);
        var identity = new Matrix3(1, 0, 0, 0, 1, 0, 0, 0, 1);
        return FuzzInputs.Near(transformed.X, x + (x * y) + (y * z)) && FuzzInputs.Near(transformed.Y, y + (z * z)) && FuzzInputs.Near(transformed.Z, z)
            && FuzzInputs.Near(restored.X, x) && FuzzInputs.Near(restored.Y, y) && FuzzInputs.Near(restored.Z, z) && matrix.Multiply(matrix.Inverse()) == identity
            && (matrix with { A = 0 }).Inverse() == default;
    });
}
