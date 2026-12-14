// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the bounds of closed subpaths, curved segments, and strokes under unequal horizontal and vertical scaling.</summary>
public sealed class PathBoundsFuzzTests
{
    /// <summary>The width of the pen with unit radius.</summary>
    private const int PenWidth = 2;

    /// <summary>The largest vertical extent in a cubic with equal raised control points occurs halfway along its length.</summary>
    private const float CurvePeak = 0.75F;

    /// <summary>Small coordinates must still identify the derivative's zero.</summary>
    private const float Tiny = 1E-12F;

    /// <summary>A rectangle under an axis-aligned transform is expanded by the transformed radius on each axis separately.</summary>
    [Test]
    public void RectangularStrokeUsesEachAxisScale() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (x, y, offset, stroked) =>
        {
            var matrix = Matrix3x2.CreateScale(x, -y) * Matrix3x2.CreateTranslation(offset, 0);
            PdfPathSegment[] segments = [new(PdfPathSegmentKind.Rectangle, 0, 0, 1, 1, 0, 0), new(PdfPathSegmentKind.Close, 0, 0, 0, 0, 0, 0)];
            var bounds = PathBounds.Measure(segments, matrix, stroked ? PenWidth : 0);
            var dx = stroked ? x : 0;
            var dy = stroked ? y : 0;
            return bounds == new PdfRectangle(offset - dx, -y - dy, offset + x + dx, dy) && PathBounds.Measure([default], matrix, PenWidth) == default;
        });

    /// <summary>Closing the subpath before a curve is equivalent to moving to the subpath origin again.</summary>
    [Test]
    public void CurvesRestartAtTheSubpathOrigin() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (extent, tiny) =>
        {
            var height = (extent + 1) * (tiny ? Tiny : 1);
            PdfPathSegment[] arch =
            [
                new(PdfPathSegmentKind.MoveTo, 0, 0, 0, 0, 0, 0),
                new(PdfPathSegmentKind.LineTo, 1, -height, 0, 0, 0, 0),
                new(PdfPathSegmentKind.Close, 0, 0, 0, 0, 0, 0),
                new(PdfPathSegmentKind.CurveTo, 0, height, 1, height, 1, 0),
            ];
            var measured = PathBounds.Measure(arch, Matrix3x2.Identity, 0);
            return measured == new PdfRectangle(0, -height, 1, height * CurvePeak);
        });

    /// <summary>A cubic with arbitrary control points stays inside the computed bounds, which never exceed the hull of the four control points.</summary>
    [Test]
    public void CurveContainsSamplesAndStaysInsideTheControlHull() =>
        Gen.Select(Gen.SByte, Gen.SByte, Gen.SByte, Gen.SByte, Gen.Byte).Sample(static (a, b, c, d, sample) =>
        {
            PdfPathSegment[] path = [new(PdfPathSegmentKind.MoveTo, 0, a, 0, 0, 0, 0), new(PdfPathSegmentKind.CurveTo, 0, b, 1, c, 1, d)];
            var box = PathBounds.Measure(path, Matrix3x2.Identity, 0);
            var t = sample / (double)byte.MaxValue;
            var bc = double.Lerp(b, c, t);
            var y = double.Lerp(double.Lerp(double.Lerp(a, b, t), bc, t), double.Lerp(bc, double.Lerp(c, d, t), t), t);
            const double tolerance = 1E-4;
            return y >= box.Bottom - tolerance && y <= box.Top + tolerance
                && box.Bottom >= Math.Min(Math.Min(a, b), Math.Min(c, d)) - tolerance && box.Top <= Math.Max(Math.Max(a, b), Math.Max(c, d)) + tolerance;
        });
}
