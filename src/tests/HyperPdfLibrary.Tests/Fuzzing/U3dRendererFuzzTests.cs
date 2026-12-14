// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.Tests.Media;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both drawing paths when a node contributes no visible triangles.</summary>
public sealed class U3dRendererFuzzTests
{
    /// <summary>The largest frame rendered by the property.</summary>
    private const int MaxSide = 32;

    /// <summary>The number of generated frames.</summary>
    private const int Samples = 32;

    /// <summary>The diffuse material attribute flag.</summary>
    private const uint DiffuseFlag = 2;

    /// <summary>The shader attribute selecting per-vertex colour.</summary>
    private const uint VertexFlag = 4;

    /// <summary>A collector returns a decoded texture only for its bound shader, and supplies zero UVs for missing or invalid coordinate indices.</summary>
    [Test]
    public void CollectsOnlyUsableCornerAttributes() =>
        Gen.Select(Gen.Int[-1, 1], Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (index, decoded, normal, flags) =>
            {
                using var budget = FuzzInputs.Budget();
                var model = U3dModelReader.Read(U3dTestScenes.RedQuad(false), U3dLimits.Default, budget.Token);
                var mesh = model.Meshes.Single();
                var node = model.Nodes.Single(static n => n.Kind == U3dNodeKind.Model);
                U3dCorner Adapt(U3dCorner corner) => corner with { Normal = index, Diffuse = index, TextureCoordinate = index };
                var faces = Array.ConvertAll(mesh.Faces, f => f with { A = Adapt(f.A), B = Adapt(f.B), C = Adapt(f.C) });
                var skin = new U3dTexture("skin", 1, 1, decoded ? [flags, flags, flags, byte.MaxValue] : []);
                var shader = new U3dShader("paint", flags | VertexFlag, "material", [skin.Name]);
                var material = U3dMaterial.Default with { Name = shader.Material, Attributes = flags };
                model = model with
                {
                    Meshes = [mesh with { Faces = faces, Normals = [normal ? Vector3.UnitY : Vector3.Zero], DiffuseColors = [Vector4.One], TextureCoordinates = [Vector4.One] }],
                    Shadings = [new(node.Name, [[shader.Name], ["missing"]])],
                    Shaders = [shader],
                    Materials = [material],
                    Textures = [skin],
                    Lights = [],
                };
                var scene = new U3dRenderScene(model);
                var styles = scene.StylesFor(node.Name, Samples);
                var triangles = U3dRenderer.Collect(model, new(MaxSide, MaxSide, null, Vector4.Zero), budget.Token).Triangles;
                return triangles.Length == faces.Length && Array.TrueForAll(triangles, t => (t.Texture == skin) == decoded && t.UvA == (index == 0 ? Vector2.One : Vector2.Zero))
                    && styles[1] == U3dSurfaceStyle.Default && styles[^1] == U3dSurfaceStyle.Default && material.UsesDiffuse == ((flags & DiffuseFlag) != 0)
                    && shader.IsLit == ((flags & 1) != 0);
            },
            iter: Samples);

    /// <summary>Empty scenes have a fallback camera, and invalid dimensions are rejected before frame allocation.</summary>
    /// <returns>The property checks.</returns>
    [Test]
    public Task ValidatesFrameSizeBeforeAllocatingPixels() =>
        Gen.Int[1, MaxSide].SampleAsync(
            static async side =>
            {
                using var budget = FuzzInputs.Budget();
                var empty = U3dModelReader.Read(ReadOnlyMemory<byte>.Empty);
                var options = new U3dRenderOptions(side, 1, null, Vector4.Zero);
                await Assert.That(U3dRenderer.Render(empty, options, budget.Token).TrianglesDrawn).IsEqualTo(0);
                U3dRenderOptions[] invalid = [options with { Width = 0 }, options with { Height = -1 }, options with { Width = U3dRenderOptions.MaxPixels + side }];
                foreach (var size in invalid)
                {
                    await Assert.That(size.IsValid).IsFalse();
                    await Assert.That(() => U3dRenderer.Collect(empty, size, budget.Token)).Throws<ArgumentException>();
                }
            },
            iter: Samples);

    /// <summary>Missing meshes and zero-area faces both leave the frame empty.</summary>
    [Test]
    public void UndrawableGeometryLeavesTheBackgroundUntouched() =>
        Gen.Select(Gen.Int[1, MaxSide], Gen.Byte).Sample(
            static (side, offset) =>
            {
                using var budget = FuzzInputs.Budget();
                var model = U3dModelReader.Read(U3dTestScenes.RedQuad(false), U3dLimits.Default, budget.Token);
                var original = model.Meshes.Single();
                var degenerate = original with { Positions = Array.ConvertAll(original.Positions, _ => new Vector3(offset, 0, 0)) };
                var options = new U3dRenderOptions(side, side, null, new(0, 0, 1, 1));
                foreach (var input in new[] { model with { Meshes = [] }, model with { Meshes = [degenerate] } })
                {
                    var frame = U3dRenderer.Render(input, options, budget.Token);
                    var list = U3dRenderer.Collect(input, options, budget.Token);
                    if (frame.TrianglesDrawn != 0 || U3dFramePixels.Count(frame, U3dFramePixels.Blue) != side * side || list.Triangles.Length != 0)
                    {
                        return false;
                    }
                }

                var visible = U3dRenderer.Collect(model, options, budget.Token);
                return visible.Width == side && visible.Height == side && visible.Background == options.Background && visible.ViewName == U3dTestScenes.CameraNode;
            },
            iter: Samples);
}
