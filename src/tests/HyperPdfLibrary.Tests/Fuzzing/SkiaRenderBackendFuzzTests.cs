// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Skia resources through the public backend factories and the drawings that consume them.</summary>
public sealed class SkiaRenderBackendFuzzTests
{
    /// <summary>Constant gradients, image shaders and vertex colours retain their colour in an opaque triangle.</summary>
    [Test]
    public void ShaderAndMeshFactoriesPreserveChannels() => Gen.Byte.Sample(static red =>
    {
        const int side = 8;
        var backend = new SkiaRenderBackend();
        var color = new PdfColor(red, 1, 0);
        var expected = new SKColor(red, 1, 0);
        PdfPoint[] triangle = [default, new(side, 0), new(0, side)];
        PdfColor[] colors = [color, color, color];
        using var flat = backend.CreateVertices(triangle, colors);
        using var uv = backend.CreateVertices(triangle, triangle, null);
        using var tinted = backend.CreateVertices(triangle, triangle, [PdfColor.White, PdfColor.White, PdfColor.White]);
        using var image = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Bgra8888), [0, 1, red, byte.MaxValue], sizeof(uint));
        using var pixels = new SKBitmap(side, side);
        using var canvas = new SKCanvas(pixels);
        using var paint = new SKPaint { Color = SKColors.White };
        canvas.DrawVertices(SkiaResources.Vertices(flat), SKBlendMode.Modulate, paint);
        if (pixels.GetPixel(1, 1) != expected)
        {
            return false;
        }

        foreach (var mode in Enum.GetValues<PdfShaderTileMode>())
        {
            using var linear = backend.CreateLinearGradient(default, new(side, 0), [color, color], [0, 1], mode);
            using var radial = backend.CreateTwoPointConicalGradient(default, 0, default, side, [color, color], [0, 1], mode);
            foreach (var shader in new[] { linear, radial })
            {
                paint.Shader = SkiaResources.Shader(shader);
                canvas.Clear();
                canvas.DrawVertices(SkiaResources.Vertices(tinted), SKBlendMode.Modulate, paint);
                if (pixels.GetPixel(1, 1) != expected)
                {
                    return false;
                }
            }

            using var sample = backend.CreateImageShader(image, mode, mode, mode == PdfShaderTileMode.Clamp, Matrix3x2.CreateScale(side));
            paint.Shader = SkiaResources.Shader(sample);
            canvas.Clear();
            canvas.DrawVertices(SkiaResources.Vertices(uv), SKBlendMode.Modulate, paint);
            if (pixels.GetPixel(1, 1) != expected)
            {
                return false;
            }
        }

        return true;
    });
}
