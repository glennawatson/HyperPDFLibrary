// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Render.Managed.Images;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks painting an image under enlargement, reduction and singular transforms.</summary>
public sealed class ImageDrawingFuzzTests
{
    /// <summary>A constant image keeps its colour under interpolation and a collapsed image does not paint.</summary>
    [Test]
    public void ImageFootprintsAndFiltering() => Gen.Byte.Sample(static level =>
    {
        const int side = 4;
        using var image = new ManagedRenderImage(side, side, ImagePixelKind.Gray, Enumerable.Repeat(level, side * side).ToArray(), side);
        using var layer = new RasterLayer();
        using var canvas = new RasterCanvas();
        layer.Resize(side * side, side * side);
        canvas.Begin(layer);
        var pixel = 0xFF000000U | (level * 0x010101U);
        var op = new PictureOp(PictureOpKind.Image, Matrix3x2.Identity) { Alpha = 1, Image = image };
        foreach (var smooth in new[] { false, true })
        {
            canvas.Style = default(RasterStyle) with { SmoothImages = smooth };
            foreach (var interpolate in new[] { false, true })
            {
                foreach (var transform in new[] { Matrix3x2.CreateScale(1, side), Matrix3x2.CreateScale(side, 1), Matrix3x2.CreateScale(side * side) })
                {
                    layer.Fill(0);
                    ImageDrawing.Draw(canvas, image, transform, op with { Flag = interpolate });
                    if (layer.Row(0)[0] != pixel || layer.Row((int)transform.M22 - 1)[(int)transform.M11 - 1] != pixel)
                    {
                        return false;
                    }
                }
            }
        }

        layer.Fill(0);
        ImageDrawing.Draw(canvas, image, default, op);
        return !layer.OwnedPixels.ContainsAnyExcept(0U);
    });
}
