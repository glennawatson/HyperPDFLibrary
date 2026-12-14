// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Media;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that equivalent free-form surface representations give the same vertices.</summary>
public sealed class U3dFreeFormDecoderFuzzTests
{
    /// <summary>The precision flags for double knots and weights.</summary>
    private const uint Doubles = 3;

    /// <summary>The largest distance allowed between corresponding vertices of the two representations.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>The number of generated patch pairs.</summary>
    private const int Samples = 32;

    /// <summary>A knot past the upper bound of the reference patch.</summary>
    private const float ExtraKnot = 2;

    /// <summary>Texture coordinates separate each position from its weight without changing either.</summary>
    [Test]
    public void ControlPointWeightsFollowTextureCoordinates() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (coordinate, weight) =>
        {
            var bytes = new U3dValueWriter(true).Vector3(Vector3.UnitY).F32(coordinate).F32(weight).ToArray();
            var reader = new U3dBitReader(bytes, null);
            var shading = new U3dShadingList(0, [1]);
            var declaration = new U3dFreeFormDeclaration("patch", 0, 1, 1, 0, [shading]);
            var points = U3dFreeFormDecoder.ReadPoints(ref reader, declaration, 0, shading, 1, 1);
            return !reader.Failed && points.Single() == new Vector4(Vector3.UnitY, weight);
        });

    /// <summary>Every dimension must fit its degree, and knot vectors must match the declared grid in both directions.</summary>
    [Test]
    public void RejectsInconsistentControlGridsAndKnotVectors() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (bezier, rational) =>
            {
                var patch = U3dFreeFormTests.Parabola(bezier) with { IsRational = rational };
                U3dSurfaceSpec[] invalid =
                [
                    patch with { Shading = 1 },
                    patch with { IndependentKnots = true },
                    patch with { DegreeU = 0 },
                    patch with { DegreeU = uint.MaxValue },
                    patch with { DegreeV = 0 },
                    patch with { DegreeV = uint.MaxValue },
                    patch with { CountU = 1 },
                    patch with { CountV = 1 },
                    patch with { CountU = uint.MaxValue, CountV = uint.MaxValue },
                    patch with { Points = [] },
                    patch with { MultiplicitiesU = [0, 1] },
                    patch with { MultiplicitiesV = [1, uint.MaxValue] },
                    patch with { KnotsU = [1, 0] },
                    patch with { KnotsV = [0, 0] },
                    patch with { UniformV = true, KnotsV = [1, 0] },
                    patch with { KnotsV = [0], MultiplicitiesV = [1] },
                    patch with { KnotsU = [0, 1, ExtraKnot], MultiplicitiesU = [patch.MultiplicitiesU[0], patch.MultiplicitiesU[1], 1] },
                ];
                foreach (var surface in invalid)
                {
                    using var budget = FuzzInputs.Budget();
                    var result = U3dModelReader.Read(U3dFreeFormTests.File(false, 0, surface), U3dLimits.Default, budget.Token);
                    if (result.Meshes.Length != 0 || result.IsComplete)
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>A declaration must fit in its block and node budget; a continuation must start at a declared surface.</summary>
    [Test]
    public void OnlyCompleteDeclaredPatchesProduceGeometry() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(
            static (bezier, rational) =>
            {
                const string name = "patch";
                var writer = new U3dFileWriter(false);
                var declaration = writer.FreeFormObject(name, 1, 1);
                var patch = U3dFreeFormTests.Parabola(bezier) with { IsRational = rational };
                var continuation = writer.FreeFormSurfaces(name, 0, patch);
                if (!U3dResourceDecoderFuzzTests.Check(declaration, U3dFreeFormDecoder.ReadDeclaration, static b => b.FreeForms.Count == 1))
                {
                    return false;
                }

                var at = 0;
                var header = U3dFrames.Next(declaration, ref at)!.Value.Data;
                var limited = new U3dModelBuilder(U3dLimits.Default with { MaxNodes = 0 }, true, CancellationToken.None);
                U3dFreeFormDecoder.ReadDeclaration(header, limited);
                return limited.FreeForms.Count == 0 && limited.Problems.Length != 0 && U3dResourceDecoderFuzzTests.Check(
                    continuation,
                    (data, b) =>
                    {
                        U3dFreeFormDecoder.ReadDeclaration(header, b);
                        U3dFreeFormDecoder.ReadContinuation(data, b);
                    },
                    static b => b.Meshes.Count == 1);
            },
            iter: Samples);

    /// <summary>Rational patches with constant weight agree with non-rational patches across encodings and knot representations.</summary>
    [Test]
    public void EquivalentPatchesAgreeOnEveryVertex() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte, Gen.UInt[0, Doubles]).Sample(
            static (bezier, compressed, offset, precision) =>
            {
                using var budget = FuzzInputs.Budget();
                var patch = U3dFreeFormTests.Parabola(bezier);
                var translated = patch with { Points = Array.ConvertAll(patch.Points, p => p with { Y = p.Y + offset }) };
                var rational = translated with
                {
                    IsRational = true,
                    UniformU = true,
                    UniformV = true,
                    Points = Array.ConvertAll(translated.Points, p => p with { W = offset + 1 }),
                };
                var model = U3dModelReader.Read(U3dFreeFormTests.File(compressed, precision, translated, rational), U3dLimits.Default, budget.Token);
                if (!model.IsComplete || model.Meshes is not [var first, var second] || first.Positions.Length != second.Positions.Length)
                {
                    return false;
                }

                for (var i = 0; i < first.Positions.Length; i++)
                {
                    if (Vector3.Distance(first.Positions[i], second.Positions[i]) > Tolerance)
                    {
                        return false;
                    }
                }

                return first.Faces.AsSpan().SequenceEqual(second.Faces);
            },
            iter: Samples);
}
