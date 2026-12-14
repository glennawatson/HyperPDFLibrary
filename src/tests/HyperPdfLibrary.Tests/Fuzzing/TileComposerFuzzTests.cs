// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks rasterised pattern periods against their recorded equivalents at high scale.</summary>
public sealed class TileComposerFuzzTests
{
    /// <summary>A cell smaller than its step leaves transparent gaps and records unchanged at high zoom.</summary>
    [Test]
    public void PeriodKeepsPaintAndTransparentGap() => Gen.Byte.Sample(static red =>
    {
        const int step = 8;
        const int cellSide = step / 2;
        const int high = 1024;
        var backend = new SkiaRenderBackend();
        using var recorder = new SKPictureRecorder();
        using var paint = new SKPaint { Color = new(red, 1, 0) };
        recorder.BeginRecording(SKRect.Create(step, step)).DrawRect(SKRect.Create(step, step), paint);
        using var source = new SkiaRenderPicture(recorder.EndRecording());
        var box = new PdfRectangle(0, 0, cellSide, cellSide);
        var raster = backend.ComposeTile(source, box, -step, step, 1);
        using var rasterOwner = raster.Image;
        if (rasterOwner is null || raster.Picture is not null || raster.Tile != PdfRect.Create(0, 0, step, step)
            || Vector2.Transform(new(rasterOwner.Width, rasterOwner.Height), raster.ImageToPattern) != new Vector2(step, step))
        {
            return false;
        }

        using var bitmap = SKBitmap.FromImage(SkiaResources.Image(rasterOwner));
        if (bitmap.GetPixel(1, 1) != paint.Color || bitmap.GetPixel(bitmap.Width - 1, bitmap.Height - 1).Alpha != 0)
        {
            return false;
        }

        foreach (var dimensions in new[] { new PdfPoint(high, step), new PdfPoint(step, high), new PdfPoint(step, step) })
        {
            var scale = dimensions.X < high && dimensions.Y < high ? float.PositiveInfinity : 1;
            var large = backend.ComposeTile(source, box, dimensions.X, dimensions.Y, scale);
            using var picture = large.Picture;
            if (picture is null || large.Image is not null || large.ImageToPattern != Matrix3x2.Identity)
            {
                return false;
            }

            using var target = new SKBitmap(step, step);
            using var canvas = new SKCanvas(target);
            canvas.Clear();
            canvas.DrawPicture(SkiaResources.Picture(picture));
            if (target.GetPixel(1, 1) != paint.Color || target.GetPixel(step - 1, step - 1).Alpha != 0)
            {
                return false;
            }
        }

        return true;
    });
}
