// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the conservative tile bounds used to skip offscreen managed drawing operations.</summary>
public sealed class TileCullingFuzzTests
{
    /// <summary>The number of pixels in one side of the target.</summary>
    private const int Side = 16;

    /// <summary>Each side is checked independently. Stroke reach, glyph margins and uncertain transforms inhibit culling.</summary>
    [Test]
    public void OutsideOperationsAreSkippedOnlyWhenSafe() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, lcd) =>
    {
        var distance = Side + Side + seed;
        var inner = new PdfRect(0, 0, Side, Side);
        var clip = new PixelRect(0, 0, Side, Side);
        using var layer = new RasterLayer();
        using var canvas = new RasterCanvas();
        layer.Resize(Side, Side);
        canvas.Begin(layer);
        canvas.Style = default(RasterStyle) with { Lcd = lcd };
        var builder = new PdfPathBuilder();
        builder.AddRect(new(0, 0, 1, 1));
        var path = builder.Detach();
        var fill = new PictureOp(PictureOpKind.Fill, Matrix3x2.Identity) { Path = path };
        var stroke = fill with { Kind = PictureOpKind.Stroke, Stroke = new(1, 0, 0, 1, default, 0) };
        var image = new PictureOp(PictureOpKind.Image, Matrix3x2.Identity);
        using var nested = new ManagedPicture([], default);
        foreach (var delta in new Vector2[] { new(distance, 0), new(0, distance), new(-distance, 0), new(0, -distance) })
        {
            var matrix = Matrix3x2.CreateTranslation(delta);
            if (!TileCulling.IsPartial(inner, matrix, clip) || TileCulling.IsPartial(default, matrix, clip)
                || !TileCulling.MissesClip(canvas, fill, matrix) || !TileCulling.MissesClip(canvas, fill with { IsText = true }, matrix)
                || !TileCulling.MissesClip(canvas, stroke, matrix) || !TileCulling.MissesClip(canvas, image, matrix)
                || TileCulling.MissesClip(canvas, fill with { Picture = nested }, matrix) || TileCulling.MissesClip(canvas, fill with { Path = null }, matrix))
            {
                return false;
            }
        }

        canvas.BeginLayer(1, false, PdfBlendMode.Normal, false);
        var nestedCull = TileCulling.MissesClip(canvas, image, Matrix3x2.CreateTranslation(distance, distance));
        canvas.EndLayer();
        return !nestedCull && !TileCulling.IsPartial(inner, Matrix3x2.Identity, clip) && !TileCulling.MissesClip(canvas, fill, Matrix3x2.Identity)
            && !TileCulling.MissesClip(canvas, image, Matrix3x2.CreateTranslation(float.MaxValue, 0));
    });
}
