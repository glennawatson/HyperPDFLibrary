// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed.Raster;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks managed text and stroke placement on the device pixel grid.</summary>
public sealed class RasterStyleFuzzTests
{
    /// <summary>A fractional offset away from rounding ties.</summary>
    private const float Quarter = 0.25F;

    /// <summary>Only upright text is hinted; sharp and contrast tables retain black and white endpoints.</summary>
    [Test]
    public void HintingAndCoverage() => Gen.Select(Gen.SByte, Gen.Byte, Gen.Bool).Sample(static (offset, value, smooth) =>
    {
        var transform = Matrix3x2.CreateTranslation(offset + Quarter, offset - Quarter);
        foreach (var hint in Enum.GetValues<PdfTextHinting>())
        {
            foreach (var edge in Enum.GetValues<PdfTextEdges>())
            {
                var quality = new PdfRenderQuality
                {
                    TextHinting = hint, TextEdges = edge, SmoothGraphics = smooth, SmoothImages = smooth,
                    TextContrast = value % (PdfRenderQuality.MaxTextContrast + 1),
                };
                var style = RasterStyle.From(quality);
                var expected = transform;
                if (hint != PdfTextHinting.None)
                {
                    expected.M32 = offset;
                }

                if (hint == PdfTextHinting.Full)
                {
                    expected.M31 = offset;
                }

                var lean = transform with { M12 = 1 };
                var skew = transform with { M21 = 1 };
                if (style.Place(transform) != expected || style.Place(lean) != lean || style.Place(skew) != skew
                    || style.Lcd != (edge == PdfTextEdges.Lcd) || style.SmoothImages != smooth || (style.ShapeTable is null) != smooth)
                {
                    return false;
                }

                if (style.TextTable is not { } table)
                {
                    continue;
                }

                byte[] span = [0, value, byte.MaxValue];
                CoverageTables.Apply(span, table);
                if (span[0] != 0 || span[^1] != byte.MaxValue || span[1] != table[value])
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Adjustment snaps only axis-aligned segments and never changes widths under a singular transform.</summary>
    [Test]
    public void StrokeWidthAndCentre() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, document) =>
    {
        var width = seed / (float)byte.MaxValue;
        foreach (var policy in Enum.GetValues<PdfStrokeAdjustment>())
        {
            foreach (var minimum in new[] { 0, 1 })
            {
                var style = RasterStyle.From(new() { StrokeAdjustment = policy, MinimumLineWidth = minimum });
                var adjusted = policy == PdfStrokeAdjustment.Always || (policy == PdfStrokeAdjustment.Document && document);
                foreach (var endpoint in new PdfPoint[] { new(1, 0), new(0, 1), new(1, 1) })
                {
                    var path = Line(endpoint);
                    var move = Matrix3x2.CreateTranslation(Quarter, Quarter);
                    var singular = default(Matrix3x2);
                    var expected = adjusted ? 1 : Math.Max(width, minimum);
                    if (!FuzzInputs.Near(style.FitStroke(path, width, ref move, document), expected) || !FuzzInputs.Near(style.FitStroke(path, width, ref singular, document), width)
                        || !FuzzInputs.Near(move.M31, adjusted && endpoint.X is 0 ? Quarter + Quarter : Quarter)
                        || !FuzzInputs.Near(move.M32, adjusted && endpoint.Y is 0 ? Quarter + Quarter : Quarter))
                    {
                        return false;
                    }

                    _ = style.FitStroke(PdfPath.Empty, width, ref move, document);
                }
            }
        }

        return true;
    });

    /// <summary>Builds a single line from the origin.</summary>
    /// <param name="end">The endpoint.</param>
    /// <returns>The managed line path.</returns>
    private static PdfPath Line(PdfPoint end)
    {
        var builder = new PdfPathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(end.X, end.Y);
        return builder.Detach();
    }
}
