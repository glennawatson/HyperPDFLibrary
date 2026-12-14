// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the linear and radial parameter assigned to pixel centres before colour lookup.</summary>
public sealed class GradientShaderFuzzTests
{
    /// <summary>A straight gradient clamps, repeats, reflects or becomes transparent at its ends.</summary>
    [Test]
    public void LinearGradientRespectsBothEdges() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (alpha, dither) =>
    {
        const int length = 8;
        var shader = new GradientShader();
        var row = new uint[length * sizeof(uint)];
        shader.Shade(0, 0, row);
        var backend = new ManagedRenderBackend();
        foreach (var mode in Enum.GetValues<PdfShaderTileMode>())
        {
            using var gradient = (ManagedRenderShader)backend.CreateLinearGradient(default, new(length, 0), [PdfColor.Black, PdfColor.White], [], mode);
            shader.Set(gradient, Matrix3x2.Identity, alpha, dither);
            shader.Shade(-length, 0, row);
            for (var i = 0; i < row.Length; i++)
            {
                var along = (i - length + OrderedDither.Centre) / length;
                var outside = along < 0 || along > 1;
                var expected = mode switch
                {
                    PdfShaderTileMode.Repeat => along - MathF.Floor(along),
                    PdfShaderTileMode.Mirror => MathF.Abs(along - ((1 + 1) * MathF.Round(along / (1 + 1)))),
                    _ => Math.Clamp(along, 0, 1),
                };
                var opacity = mode == PdfShaderTileMode.Decal && outside ? 0 : alpha;
                var pixel = row[i];
                if ((pixel >> 0x18) != opacity || (byte)pixel != (byte)(pixel >> 0x08) || (byte)pixel != (byte)(pixel >> 0x10) || Math.Abs((byte)pixel - (expected * opacity)) > 1 + 1)
                {
                    return false;
                }
            }
        }

        using var empty = (ManagedRenderShader)backend.CreateLinearGradient(default, default, [], [], PdfShaderTileMode.Clamp);
        shader.Set(empty, Matrix3x2.Identity, byte.MaxValue, false);
        shader.Shade(0, 0, row);
        return row.AsSpan().IndexOfAnyExcept(0U) < 0;
    });

    /// <summary>A radial gradient paints only where the sample lies on a circle of nonnegative radius.</summary>
    [Test]
    public void RadialRejectsNegativeRadii() => Gen.Byte.Sample(static red =>
    {
        var color = new PdfColor(red, 0, 1);
        var expected = 0xFF000001U | ((uint)red << 0x10);
        var shader = new GradientShader();
        return RadialPixel(shader, color, 0, 1, 1, 1, 0) == expected && RadialPixel(shader, color, 0, 1, 1, -1, 0) == 0
            && RadialPixel(shader, color, 0, 1, 1, 0, 1) == 0 && RadialPixel(shader, color, 0, 0, 1, 1, 0) == expected
            && RadialPixel(shader, color, 1, 0, 0, 1, 0) == expected && RadialPixel(shader, color, 0, 1, 0, 0, 1) == 0
            && RadialPixel(shader, color, 0, sizeof(ushort), 1, -1, 0) == 0;
    });

    /// <summary>Samples an opaque constant-colour gradient with centres on the X axis and its pixel centre at the requested point.</summary>
    /// <param name="shader">The shader to reuse.</param>
    /// <param name="color">The colour of every valid circle.</param>
    /// <param name="startRadius">The starting radius.</param>
    /// <param name="end">The end centre's X coordinate.</param>
    /// <param name="endRadius">The ending radius.</param>
    /// <param name="x">The sample's X coordinate.</param>
    /// <param name="y">The sample's Y coordinate.</param>
    /// <returns>The premultiplied sample.</returns>
    private static uint RadialPixel(GradientShader shader, PdfColor color, float startRadius, float end, float endRadius, int x, int y)
    {
        using var gradient = (ManagedRenderShader)new ManagedRenderBackend().CreateTwoPointConicalGradient(default, startRadius, new(end, 0), endRadius, [color], [0], PdfShaderTileMode.Clamp);
        shader.Set(gradient, Matrix3x2.CreateTranslation(-OrderedDither.Centre, -OrderedDither.Centre), byte.MaxValue, false);
        Span<uint> value = stackalloc uint[1];
        shader.Shade(x, y, value);
        return value[0];
    }
}
