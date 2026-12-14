// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks native surface replay against the pixel returned by a surface snapshot.</summary>
public sealed class SkiaDrawingSessionFuzzTests
{
    /// <summary>Reusable grayscale paint affects only grayscale draws. Incompatible and disposed targets reject replay.</summary>
    [Test]
    public void SurfaceReplayRetainsRequestedColour() => Gen.Byte.Sample(static red =>
    {
        var backend = new SkiaRenderBackend();
        var session = new SkiaDrawingSession();
        var info = new SKImageInfo(1, 1, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var recorder = new SKPictureRecorder();
        using var pen = new SKPaint { Color = new(red, 0, byte.MaxValue) };
        recorder.BeginRecording(SKRect.Create(1, 1)).DrawRect(SKRect.Create(1, 1), pen);
        using var picture = new SkiaRenderPicture(recorder.EndRecording());
        using var foreign = new ManagedRenderTarget(new byte[sizeof(uint)], 1, 1, sizeof(uint));
        using var target = new SkiaSurfaceRenderTarget(SKSurface.Create(info), info);
        foreach (var gray in new[] { true, true, false })
        {
            if (!session.DrawPage(picture, gray ? picture : null, Matrix3x2.Identity, target, gray))
            {
                return false;
            }

            using var snapshot = target.Snapshot();
            using var bitmap = SKBitmap.FromImage(snapshot);
            var pixel = bitmap.GetPixel(0, 0);
            if (gray ? pixel.Red != pixel.Green || pixel.Blue != pixel.Red || pixel.Alpha != byte.MaxValue : pixel != pen.Color)
            {
                return false;
            }
        }

        using var image = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [red], 1);
        var released = new SkiaSurfaceRenderTarget(SKSurface.Create(info), info);
        released.Dispose();
        return !session.DrawPage(picture, null, Matrix3x2.Identity, released, true) && !session.DrawPage(picture, null, Matrix3x2.Identity, foreign, false)
            && !session.DrawImage(image, new([], 0, 1, 0));
    });
}
