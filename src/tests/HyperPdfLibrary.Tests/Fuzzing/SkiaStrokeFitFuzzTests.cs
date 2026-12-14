// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks fitted stroke widths and grid positions in device space.</summary>
public sealed class SkiaStrokeFitFuzzTests
{
    /// <summary>A quarter pixel offset, away from a rounding tie.</summary>
    private const float Quarter = 0.25F;

    /// <summary>A half-pixel offset places an odd-width stroke symmetrically about a pixel centre.</summary>
    private const float Half = 0.5F;

    /// <summary>Even widths snap to grid lines and odd widths snap to pixel centres.</summary>
    [Test]
    public void FittedAxisAlignedShapesCoverWholePixels() => Gen.Select(Gen.SByte, Gen.Byte).Sample(static (offset, width) =>
    {
        var origin = offset + Quarter;
        var snap = (width & 1) != 0 ? offset + Half : offset;
        var a = new SKPoint(origin, origin);
        var identity = Matrix3x2.Identity;
        var plane = SKMatrix.Identity;
        var box = new SKRect(origin, origin, origin + 1, origin + 1);
        return SkiaStrokeFit.TryFitLine(a, new(origin, origin + 1), identity, plane, width, out var v) && v.From.X - snap is 0 && v.To.X - snap is 0
            && SkiaStrokeFit.TryFitLine(a, new(origin + 1, origin), identity, plane, width, out var h) && h.From.Y - snap is 0 && h.To.Y - snap is 0
            && !SkiaStrokeFit.TryFitLine(a, new(origin + 1, origin + 1), identity, plane, width, out _)
            && SkiaStrokeFit.TryFitRectangle(box, identity, plane, width, out var rect) && rect == new SKRect(snap, snap, snap + 1, snap + 1)
            && !SkiaStrokeFit.TryFitRectangle(box, identity with { M12 = 1 }, plane, width, out _)
            && !SkiaStrokeFit.TryFitRectangle(box, identity with { M21 = 1 }, plane, width, out _);
    });

    /// <summary>Minimum-width and stroke-adjustment policies are independent of the sign of the device matrix.</summary>
    [Test]
    public void DeviceWidthMatchesPolicy() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, page) =>
    {
        var width = (float)seed / byte.MaxValue;
        var device = SkiaStrokeFit.DeviceScale(Matrix3x2.CreateScale(-1, 1));
        foreach (var policy in Enum.GetValues<PdfStrokeAdjustment>())
        {
            foreach (var minimum in new[] { 0, 1 })
            {
                var quality = new PdfRenderQuality { StrokeAdjustment = policy, MinimumLineWidth = minimum };
                var adjust = policy == PdfStrokeAdjustment.Always || (policy == PdfStrokeAdjustment.Document && page);
                var actual = SkiaStrokeFit.Resolve(quality, page, width, device);
                var expected = MathF.Max(minimum, adjust ? MathF.Max(1, MathF.Round(width)) : width);
                if (actual.Width - expected is not 0 || actual.Fitted != (adjust || minimum > 0)
                    || SkiaStrokeFit.Resolve(quality, page, width, 0) != new SkiaStrokeFit.FittedWidth(width, false))
                {
                    return false;
                }
            }
        }

        return device is 1;
    });
}
