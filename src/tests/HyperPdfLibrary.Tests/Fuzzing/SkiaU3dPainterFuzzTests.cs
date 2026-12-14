// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks solid and textured batches in drawing order against their expected pixel colours.</summary>
public sealed class SkiaU3dPainterFuzzTests
{
    /// <summary>Repeated texture runs may be separated by plain geometry. The last triangle covers earlier ones.</summary>
    [Test]
    public void LastTriangleWinsWithoutChangingBackground() => Gen.Byte.Sample(static channel =>
    {
        const int side = 8;
        using var bitmap = new SKBitmap(side, side);
        using var canvas = new SKCanvas(bitmap);
        var texture = new U3dTexture(string.Empty, 1, 1, [channel, byte.MaxValue, 0, byte.MaxValue]);
        var plain = new U3dScreenTriangle(default, new(side, 0), new(0, side), 1, Vector3.One, Vector3.One, Vector3.One, default, Vector2.UnitX, Vector2.UnitY, 1, null);
        var textured = plain with { Texture = texture };
        var background = new Vector4(0, channel / (float)byte.MaxValue, 1, 1);
        var frame = new U3dTriangleList(side, side, background, [textured, textured, plain, textured], string.Empty);
        SkiaU3dPainter.Paint(canvas, frame);
        if (bitmap.GetPixel(1, 1) != new SKColor(channel, byte.MaxValue, 0) || bitmap.GetPixel(side - 1, side - 1) != new SKColor(0, channel, byte.MaxValue))
        {
            return false;
        }

        SkiaU3dPainter.Paint(canvas, frame with { Triangles = [textured, plain] });
        if (bitmap.GetPixel(1, 1) != SKColors.White)
        {
            return false;
        }

        SkiaU3dPainter.Paint(canvas, frame with { Triangles = [] });
        return bitmap.GetPixel(1, 1) == new SKColor(0, channel, byte.MaxValue);
    });
}
