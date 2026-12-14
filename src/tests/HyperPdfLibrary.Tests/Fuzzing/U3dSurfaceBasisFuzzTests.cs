// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the partition of unity for linear patches and their defined behaviour at coincident knots.</summary>
public sealed class U3dSurfaceBasisFuzzTests
{
    /// <summary>The two weights of a degree-one basis.</summary>
    private const int Linear = 2;

    /// <summary>The three control points of two joined linear pieces.</summary>
    private const int Points = 3;

    /// <summary>The error allowed in a weight.</summary>
    private const double Tolerance = 1e-10;

    /// <summary>Adjacent linear Bezier and B-spline pieces agree on the active span and its weights.</summary>
    [Test]
    public void BasisAgreesOnAdjacentPieces() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, last) =>
        {
            var fraction = (double)offset / byte.MaxValue;
            var parameter = last ? 1 + fraction : fraction;
            var bezier = new double[Linear];
            var spline = new double[Linear];
            var a = U3dSurfaceBasis.Evaluate([0, 1, Linear], 1, Points, true, parameter, bezier);
            var b = U3dSurfaceBasis.Evaluate([0, 0, 1, Linear, Linear], 1, Points, false, parameter, spline);
            return a == b && a == (parameter >= 1 ? 1 : 0) && Math.Abs(bezier.Sum() - 1) < Tolerance && bezier.AsSpan().SequenceEqual(spline);
        });

    /// <summary>Collapsed spans and zero-weight control points produce a finite collapsed mesh.</summary>
    [Test]
    public void CollapsedPatchHasNoArea() =>
        Gen.Byte.Sample(static coordinate =>
        {
            var weights = new double[Linear];
            _ = U3dSurfaceBasis.Evaluate([coordinate, coordinate], 1, Linear, true, coordinate, weights);
            if (!weights.AsSpan().SequenceEqual([1D, 0D]))
            {
                return false;
            }

            _ = U3dSurfaceBasis.Evaluate([coordinate, coordinate, coordinate, coordinate], 1, Linear, false, coordinate, weights);
            var surface = new U3dSurface(true, 1, 1, [0, 1], [0, 1], Linear, Linear, [Vector4.Zero, Vector4.Zero, Vector4.Zero, Vector4.Zero], 0);
            var mesh = U3dSurfaceMesher.Mesh("Flat", surface);
            return weights.Sum() == 0 && Array.TrueForAll(mesh.Positions, static p => p == Vector3.Zero) && Array.TrueForAll(mesh.Normals, static n => n == Vector3.Zero);
        });
}
