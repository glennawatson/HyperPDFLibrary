// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Media;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how corners are read when a mesh carries several texture coordinate layers.</summary>
public sealed class U3dMeshDecoderFuzzTests
{
    /// <summary>The number of distinct texture coordinates and layers.</summary>
    private const uint LayerCount = 2;

    /// <summary>The number of corners of a triangle.</summary>
    private const int Corners = 3;

    /// <summary>The shading flags for per-vertex diffuse and specular colours.</summary>
    private const uint BothColours = 3;

    /// <summary>The face, position, normal, diffuse, specular and texture counts in a base block.</summary>
    private const int Counts = 6;

    /// <summary>The number of generated declarations.</summary>
    private const int Samples = 12;

    /// <summary>Every corner needs a valid position and, unless excluded, a valid normal.</summary>
    [Test]
    public void BrokenCornerIndicesRejectTheMesh() =>
        Gen.Int[0, Corners - 1].Sample(static corner =>
        {
            var writer = new U3dFileWriter(false);
            var spec = U3dTestScenes.Quad("quad", 1);
            var face = spec.Faces[0];
            var invalidPositions = face.Positions.ToArray();
            invalidPositions[corner] = uint.MaxValue;
            var invalidNormals = face.Normals.ToArray();
            invalidNormals[corner] = uint.MaxValue;
            return Rejected(spec with { Faces = [face with { Positions = invalidPositions }] })
                && Rejected(spec with { Faces = [face with { Normals = invalidNormals }] })
                && Rejected(spec with { Normals = [] });

            bool Rejected(U3dMeshSpec broken)
            {
                var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
                var at = 0;
                U3dMeshDecoder.ReadDeclaration(U3dFrames.Next(writer.MeshDeclaration(broken, false), ref at)!.Value.Data, builder);
                at = 0;
                U3dMeshDecoder.ReadBase(U3dFrames.Next(writer.BaseMesh(broken, false), ref at)!.Value.Data, builder);
                return builder.Meshes.Count == 0 && builder.Problems.Length != 0;
            }
        });

    /// <summary>Each declared array bounds its own base count and no prefix of a base mesh publishes a partial face.</summary>
    [Test]
    public void BaseDataMustMatchItsDeclaration() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (excludeNormals, resolution) =>
            {
                var writer = new U3dFileWriter(false);
                var spec = U3dTestScenes.Quad("quad", resolution);
                var at = 0;
                var header = U3dFrames.Next(writer.MeshDeclaration(spec, excludeNormals), ref at)!.Value.Data;
                var block = writer.BaseMesh(spec, excludeNormals);
                if (!U3dResourceDecoderFuzzTests.Check(
                    block,
                    (data, builder) =>
                    {
                        U3dMeshDecoder.ReadDeclaration(header, builder);
                        U3dMeshDecoder.ReadBase(data, builder);
                    },
                    b => b.Meshes.SingleOrDefault()?.Faces.Length == spec.Faces.Length))
                {
                    return false;
                }

                at = 0;
                var data = U3dFrames.Next(block, ref at)!.Value.Data;
                var first = sizeof(ushort) + spec.Name.Length + sizeof(uint);
                for (var i = 0; i < Counts; i++)
                {
                    var changed = data.ToArray();
                    BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(first + (i * sizeof(uint))), uint.MaxValue);
                    var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
                    U3dMeshDecoder.ReadDeclaration(header, builder);
                    U3dMeshDecoder.ReadBase(changed, builder);
                    if (builder.Problems.Length == 0 || builder.Meshes.Count != 0)
                    {
                        return false;
                    }
                }

                var limits = excludeNormals ? U3dLimits.Default with { MaxPositions = 0 } : U3dLimits.Default with { MaxFaces = 0 };
                var limited = new U3dModelBuilder(limits, true, CancellationToken.None);
                U3dMeshDecoder.ReadDeclaration(header, limited);
                return limited.Problems.Length != 0 && limited.MeshDeclarations.Count == 0;
            },
            iter: Samples);

    /// <summary>The first texture coordinate is retained regardless of the coordinate chosen by the second layer.</summary>
    [Test]
    public void ExtraLayersDoNotReplaceTheFirstCoordinate() =>
        Gen.Select(Gen.UInt[0, 1], Gen.Bool).Sample(static (first, excludeNormals) =>
        {
            const string name = "mesh";
            var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
            builder.MeshDeclarations[name] = new(name, excludeNormals, 1, 1, 1, 1, 1, LayerCount, [new(BothColours, [LayerCount, 1])], 1, 1);
            var data = new U3dValueWriter(true).String(name).U32(0).U32(1).U32(1).U32(1).U32(1).U32(1).U32(LayerCount)
                .Vector3(Vector3.Zero).Vector3(Vector3.One).Vector4(Vector4.One).Vector4(Vector4.One).Vector4(Vector4.Zero).Vector4(Vector4.One).U32(0);
            for (var corner = 0; corner < Corners; corner++)
            {
                _ = data.U32(0);
                if (!excludeNormals)
                {
                    _ = data.U32(0);
                }

                _ = data.U32(0).U32(0).U32(first).U32(1 - first);
            }

            U3dMeshDecoder.ReadBase(data.ToArray(), builder);
            var face = builder.Meshes.Single().Faces.Single();
            var expected = new U3dCorner(0, excludeNormals ? -1 : 0, 0, (int)first);
            return face.A == expected && face.B == expected && face.C == expected && builder.Problems.Length == 0;
        });
}
