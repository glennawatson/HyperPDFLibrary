// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Tests.Creation;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the pixels drawn by shapes and the lifetime of their transformations and clipping paths.</summary>
public sealed class PdfCanvasShapeMixinsFuzzTests
{
    /// <summary>The square test page in points and pixels.</summary>
    private const int Side = 64;

    /// <summary>The size of the square containing the test shapes.</summary>
    private const int Box = 28;

    /// <summary>The far corner painted after restoring the graphics state.</summary>
    private const int Mark = 50;

    /// <summary>The generated combinations to render.</summary>
    private const int Samples = 24;

    /// <summary>Clips and transforms around a group of shapes cannot change a later rectangle's position or colour.</summary>
    [Test]
    public void RestoringStateLeavesTheNextShapeAlone() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(
            static (angle, fill, stroke) =>
            {
                var creator = new PdfDocumentCreator(new());
                var canvas = creator.BeginPage(Side, Side);
                try
                {
                    var color = PdfCanvasColor.Cmyk(1, 0, 1, 0);
                    var pen = new PdfPen(color, 1) { Dash = new float[] { 1, 1 }, DashPhase = 1 };
                    var style = new PdfShapeStyle(fill ? color : null, stroke ? pen : null);
                    PdfPoint[] points = [new(0, 0), new(Box, 0), new(Box, Box), new(0, Box)];
                    canvas.SaveState();
                    canvas.ClipRectangle(0, 0, Box, Box);
                    canvas.ClipEllipse(0, 0, Box, Box);
                    canvas.ClipPolygon(points);
                    canvas.ClipRoundedRectangle(0, 0, Box, Box, angle);
                    canvas.Translate(1, 1);
                    canvas.Rotate(angle);
                    canvas.Skew(1, -1);
                    canvas.Scale(1, 1);
                    canvas.Transform(1, 0, 0, 1, 0, 1);
                    canvas.DrawRectangle(style, 0, 0, Box, Box);
                    canvas.DrawRoundedRectangle(style, 0, 0, Box, Box, angle);
                    canvas.DrawEllipse(style, 0, 0, Box, Box);
                    canvas.DrawArc(pen, 0, 0, Box, Box, angle, -angle);
                    canvas.DrawPie(style, 0, 0, Box, Box, angle, angle);
                    canvas.DrawPolygon(style, points);
                    canvas.DrawPolyline(pen, points);
                    canvas.DrawCurve(pen, points);
                    canvas.DrawCurve(pen, points.AsSpan(0, points.Length - 1), 1);
                    canvas.DrawClosedCurve(style, points, 1);
                    canvas.RestoreState();
                    canvas.DrawRectangle(PdfShapeStyle.Filled(PdfCanvasColor.Rgb(1, 0, 0)), Mark, Mark, Side - Mark, Side - Mark);
                    _ = canvas.Finish();
                }
                finally
                {
                    canvas.Dispose();
                }

                using var page = new RenderTestPage(creator.ToArray());
                var image = page.RenderPage();
                return CreationTestKit.PixelAt(image, Mark + 1, Side - Mark - 1) == new PixelColor(byte.MaxValue, 0, 0)
                    && CreationTestKit.PixelAt(image, Mark + 1, Side - 1) == new PixelColor(byte.MaxValue, byte.MaxValue, byte.MaxValue);
            },
            iter: Samples);
}
