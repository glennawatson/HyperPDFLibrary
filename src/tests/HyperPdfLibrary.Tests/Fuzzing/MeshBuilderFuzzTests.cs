// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the topology and colours decoded from triangle, lattice and patch shadings.</summary>
public sealed class MeshBuilderFuzzTests
{
    /// <summary>The vertices in a triangle.</summary>
    private const int Corners = 3;

    /// <summary>The entire unsigned 32-bit coordinate range maps onto the declared endpoints.</summary>
    [Test]
    public void FullWidthMeshCoordinatesReachBothEnds() => Gen.Byte.Sample(static gray =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), ManagedTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = Dictionary(store, PdfShadingKind.FreeForm);
        dict.Set(KnownName.BitsPerCoordinate, PdfValue.FromInteger(sizeof(int) * PdfColorSpace.ByteBits));
        byte[] data = [0, 0, 0, 0, 0, 0, 0, 0, 0, gray, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0, gray, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, gray];
        return Parse(dict, data)?.GetMesh(1)?.Chunks is [ManagedRenderVertices chunk]
            && chunk.Positions.SequenceEqual(new PdfPoint[] { new(0, 0), new(byte.MaxValue, 0), new(0, byte.MaxValue) });
    });

    /// <summary>An unreadable stream does not turn into a partially drawn mesh.</summary>
    [Test]
    public void UnreadableVerticesHaveNoMesh() => Gen.Byte.Sample(static seed =>
    {
        using var broken = new InvalidDataReadStream([seed]);
        using var file = new StreamPdfByteSource(broken);
        var dict = Dictionary(null, PdfShadingKind.FreeForm);
        var stream = new PdfStream(dict, file, 0, 1, default, false);
        var shading = PdfShading.Parse(PdfValue.FromStream(stream), null);
        return shading is not null && shading.GetMesh(1) is null;
    });

    /// <summary>All three edge flags select the advertised corners from the previous triangle.</summary>
    [Test]
    public void FreeFormEdgesAndLatticeRows() => Gen.Byte.Sample(static gray =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), ManagedTestRegistration.CreateServices().PasswordlessOpenOptions);
        var free = Dictionary(store, PdfShadingKind.FreeForm);
        byte[] data = [0, 0, 0, gray, 0, 1, 0, gray, 0, 0, 1, gray, 1, 1, 1, gray, 0x02, 0x02, 0, gray];
        var shading = Parse(free, data);
        var mesh = shading?.GetMesh(1);
        if (mesh?.Chunks is not [ManagedRenderVertices vertices] || shading!.GetShader() is not null || !ReferenceEquals(mesh, shading.GetMesh(0))
            || mesh.Ramp is not null || vertices.Colors is not { } colors || Array.Exists(colors, c => c != new PdfColor(gray, gray, gray))
            || !vertices.Positions.SequenceEqual(new PdfPoint[] { new(0, 0), new(1, 0), new(0, 1), new(1, 0), new(0, 1), new(1, 1), new(1, 0), new(1, 1), new(0x02, 0) }))
        {
            return false;
        }

        var lattice = Dictionary(store, PdfShadingKind.Lattice);
        lattice.Add(KnownName.VerticesPerRow, PdfValue.FromInteger(sizeof(ushort)));
        byte[] rows = [0, 0, gray, 1, 0, gray, 0, 1, gray, 1, 1, gray];
        var grid = Parse(lattice, rows)?.GetMesh(1);
        return grid?.Chunks is [ManagedRenderVertices chunk] && chunk.Positions.Length == Corners * sizeof(ushort)
            && chunk.Positions[0] == new PdfPoint(0, 0) && chunk.Positions[^1] == new PdfPoint(0, 1)
            && Parse(free, data[..sizeof(uint)])?.GetMesh(1) is null && Parse(lattice, rows[..^1])?.GetMesh(1) is null;
    });

    /// <summary>Short rows, huge declared widths and missing decode ranges cannot invent a triangle.</summary>
    [Test]
    public void IncompleteMeshesAreEmpty() => Gen.Byte.Sample(static seed =>
    {
        var dict = Dictionary(null, PdfShadingKind.Lattice);
        dict.Add(KnownName.VerticesPerRow, PdfValue.FromInteger(1));
        if (Parse(dict, [seed])?.GetMesh(1) is not null)
        {
            return false;
        }

        dict.Set(KnownName.VerticesPerRow, PdfValue.FromInteger(int.MaxValue));
        if (Parse(dict, [seed])?.GetMesh(1) is not null)
        {
            return false;
        }

        dict.Set(KnownName.Decode, FixTestHelpers.Numbers(0));
        if (Parse(dict, [seed])?.GetMesh(1) is not null)
        {
            return false;
        }

        dict.Set(KnownName.Decode, default);
        return Parse(dict, [])?.GetMesh(1) is null && PdfShading.Parse(PdfValue.FromDictionary(dict), null) is null;
    });

    /// <summary>Patch colour and endpoints survive tessellation and edge sharing for both patch formats.</summary>
    [Test]
    public void PatchGridsShareEdges() => Gen.Byte.Sample(static gray =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), ManagedTestRegistration.CreateServices().PasswordlessOpenOptions);
        foreach (var kind in new[] { PdfShadingKind.Coons, PdfShadingKind.Tensor })
        {
            var points = kind == PdfShadingKind.Coons ? 0x0C : 0x10;
            var first = new byte[1 + (points * sizeof(ushort)) + sizeof(uint)];
            first.AsSpan(1, points * sizeof(ushort)).Fill(1);
            first.AsSpan(first.Length - sizeof(uint)).Fill(gray);
            var next = new byte[1 + ((points - sizeof(uint)) * sizeof(ushort)) + sizeof(ushort)];
            next.AsSpan(1, next.Length - Corners).Fill(1);
            next.AsSpan(next.Length - sizeof(ushort)).Fill(gray);
            var dict = Dictionary(store, kind);
            if (Parse(dict, [1, gray])?.GetMesh(1) is not null || Parse(dict, first[..^1])?.GetMesh(1) is not null)
            {
                return false;
            }

            for (var edge = 1; edge <= Corners; edge++)
            {
                next[0] = (byte)edge;
                var shading = Parse(dict, [.. first, .. next]);
                var mesh = shading?.GetMesh(float.NaN);
                if (mesh?.Chunks is not [ManagedRenderVertices triangles] || !ReferenceEquals(mesh, shading!.GetMesh(0))
                    || !ReferenceEquals(mesh, shading.GetMesh(1)) || ReferenceEquals(mesh, shading.GetMesh(float.MaxValue))
                    || triangles.Positions.Length != 0x30 || triangles.Colors is null || Array.Exists(triangles.Colors, c => c != new PdfColor(gray, gray, gray)))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Creates a byte-aligned gray mesh dictionary with one device unit per raw coordinate.</summary>
    /// <param name="store">The store providing the drawing backend.</param>
    /// <param name="kind">The mesh kind.</param>
    /// <returns>The mesh parameters.</returns>
    internal static PdfDictionary Dictionary(PdfObjectStore? store, PdfShadingKind kind)
    {
        var dict = new PdfDictionary(store);
        dict.Add(KnownName.ShadingType, PdfValue.FromInteger((int)kind));
        dict.Add(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceGray));
        dict.Add(KnownName.BitsPerCoordinate, PdfValue.FromInteger(PdfColorSpace.ByteBits));
        dict.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(PdfColorSpace.ByteBits));
        dict.Add(KnownName.BitsPerFlag, PdfValue.FromInteger(PdfColorSpace.ByteBits));
        dict.Add(KnownName.Decode, FixTestHelpers.Numbers(0, byte.MaxValue, 0, byte.MaxValue, 0, 1));
        return dict;
    }

    /// <summary>Parses mesh bytes using the supplied shading dictionary.</summary>
    /// <param name="dict">The parameters.</param>
    /// <param name="data">The encoded vertices or patches.</param>
    /// <returns>The parsed shading.</returns>
    internal static PdfShading? Parse(PdfDictionary dict, byte[] data) => PdfShading.Parse(PdfValue.FromStream(new(dict, data)), null);
}
