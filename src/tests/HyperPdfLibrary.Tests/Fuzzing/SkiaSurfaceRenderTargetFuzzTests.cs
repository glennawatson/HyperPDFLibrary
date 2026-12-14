// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the surface layout contract and lifetime of a snapshot.</summary>
public sealed class SkiaSurfaceRenderTargetFuzzTests
{
    /// <summary>Both channel orders preserve painted pixels after the surface owner is disposed.</summary>
    [Test]
    public void SnapshotOutlivesSurface() => Gen.Byte.Sample(static channel =>
    {
        const int maxSide = 16;
        var side = 1 + (channel % maxSide);
        using var srgb = SKColorSpace.CreateSrgb();
        foreach (var order in new[] { SKColorType.Rgba8888, SKColorType.Bgra8888 })
        {
            var info = new SKImageInfo(side, 1, order, SKAlphaType.Premul, order == SKColorType.Rgba8888 ? srgb : null);
            var target = new SkiaSurfaceRenderTarget(SKSurface.Create(info), info);
            if (!target.IsValid || target.Width != side || target.Height != 1)
            {
                target.Dispose();
                return false;
            }

            var color = new SKColor(channel, 1, 0);
            target.Canvas.Clear(color);
            using var snapshot = target.Snapshot();
            target.Dispose();
            target.Dispose();
            using var pixels = SKBitmap.FromImage(snapshot);
            if (pixels.GetPixel(side - 1, 0) != color || target.IsValid || !IsDisposed(() => _ = target.Canvas) || !IsDisposed(() => target.Snapshot().Dispose()))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Each unsupported part of an image description is independently rejected.</summary>
    [Test]
    public void UnsupportedLayoutsDoNotTakeOwnership() => Gen.Byte.Sample(static channel =>
    {
        var valid = new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(valid);
        using var linear = SKColorSpace.CreateSrgbLinear();
        SKImageInfo[] layouts = [valid.WithSize(new(0, 1)), valid.WithSize(new(1, 0)), valid.WithColorType(SKColorType.Gray8), valid.WithAlphaType(SKAlphaType.Unpremul), valid.WithColorSpace(linear)];
        foreach (var invalid in layouts)
        {
            try
            {
                using var target = new SkiaSurfaceRenderTarget(surface, invalid);
                return false;
            }
            catch (ArgumentException error) when (error.ParamName == "info")
            {
                surface.Canvas.Clear(new(channel, 0, 0));
            }
        }

        return true;
    });

    /// <summary>Checks an access that requires the live surface.</summary>
    /// <param name="access">The attempted access.</param>
    /// <returns>Whether the owner rejected the access.</returns>
    private static bool IsDisposed(Action access)
    {
        try
        {
            access();
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }
}
