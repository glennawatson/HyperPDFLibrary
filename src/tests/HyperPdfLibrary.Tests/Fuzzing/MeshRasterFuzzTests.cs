// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks interpolated mesh coverage against the area bounded by a triangle's three edges.</summary>
public sealed class MeshRasterFuzzTests
{
    /// <summary>The width of the test surface in pixels.</summary>
    private const int Side = 8;

    /// <summary>A triangle with equal corner colours paints the same colour in either winding direction, but only inside the clip.</summary>
    [Test]
    public void ConstantTriangleHonoursEdgesAndClip() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (red, alpha, masked, dither) =>
    {
        var color = new PdfColor(red, 0, byte.MaxValue);
        var expected = ((uint)alpha << 0x18) | ((uint)(((red * alpha) + (byte.MaxValue / sizeof(ushort))) / byte.MaxValue) << 0x10) | alpha;
        using var target = new RasterLayer();
        target.Resize(Side, Side);
        using var clip = new ClipStack();
        clip.Reset(Side, Side);
        if (masked)
        {
            using var shape = new CoverageBuffer();
            using var edges = new EdgeList();
            CoverageBufferFuzzTests.FillRectangle(shape, edges, Side, Side, 1, Side - 1);
            clip.IntersectShape(shape, false, new byte[Side]);
        }

        PdfPoint[] points = [default, new(Side, 0), new(0, Side)];
        foreach (var blend in new[] { PdfBlendMode.Normal, PdfBlendMode.Multiply })
        {
            for (var i = 0; i < points.Length; i++)
            {
                target.Fill(0);
                using var vertices = new ManagedRenderVertices(points, null, [color, color, color]);
                MeshRaster.Draw(target, clip, vertices, new(null, Matrix3x2.Identity, alpha, blend) { Dither = dither });
                for (var y = 0; y < Side; y++)
                {
                    for (var x = 0; x < Side; x++)
                    {
                        var clipped = masked && (x == 0 || y == 0 || x == Side - 1 || y == Side - 1);
                        if (target.Row(y)[x] != (x + y < Side && !clipped ? expected : 0))
                        {
                            return false;
                        }
                    }
                }

                points = [points[1], points[^1], points[0]];
            }

            Array.Reverse(points);
        }

        return true;
    });

    /// <summary>Ramp coordinates select the requested stop; empty ramps, invalid coordinates and degenerate triangles leave the surface clear.</summary>
    [Test]
    public void RampColourAndEmptyMeshes() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (green, dither) =>
    {
        using var layer = new RasterLayer();
        layer.Resize(Side, Side);
        using var clip = new ClipStack();
        clip.Reset(Side, Side);
        var backend = new ManagedRenderBackend();
        PdfPoint[] points = [default, new(Side, 0), new(0, Side)];
        var color = new PdfColor(1, green, 0);
        foreach (var mode in new[] { 0, 1, sizeof(ushort), sizeof(uint), sizeof(ulong) })
        {
            var end = mode == sizeof(ushort) ? default : new PdfPoint(1, 0);
            using var ramp = (ManagedRenderShader)backend.CreateLinearGradient(default, end, mode == 0 ? [] : [color], [], PdfShaderTileMode.Clamp);
            var coordinate = new PdfPoint(mode == 1 ? float.NaN : 1, 0);
            using var mesh = new ManagedRenderVertices(points, mode == sizeof(uint) ? null : [coordinate, coordinate, coordinate], null);
            layer.Fill(0);
            MeshRaster.Draw(layer, clip, mesh, new(ramp, Matrix3x2.Identity, byte.MaxValue, PdfBlendMode.Normal) { Dither = dither });
            var expected = mode is 0 or 1 ? 0 : 0xFF010000U | ((uint)green << 0x08);
            if (layer.Row(0)[0] != expected || layer.Row(0)[1] != expected || layer.Row(Side - 1)[Side - 1] != 0)
            {
                return false;
            }
        }

        layer.Fill(0);
        using var empty = new ManagedRenderVertices([default, default, default, .. points], null, null);
        MeshRaster.Draw(layer, clip, empty, new(null, Matrix3x2.Identity, byte.MaxValue, PdfBlendMode.Normal));
        MeshRaster.Draw(layer, clip, empty, new(null, Matrix3x2.CreateTranslation(Side, Side), byte.MaxValue, PdfBlendMode.Normal));
        return layer.Row(0).IndexOfAnyExcept(0U) < 0;
    });
}
