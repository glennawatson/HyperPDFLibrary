// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks clamping and how independent quality choices affect glyph masks and device-specific pictures.</summary>
public sealed class PdfRenderQualityFuzzTests
{
    /// <summary>Only settings that affect pixels make a recording specific to a device matrix.</summary>
    [Test]
    public void EffectiveSettingsDetermineTheRecording() => Gen.Select(Gen.Enum<PdfTextEdges>(), Gen.Enum<PdfTextHinting>(), Gen.Enum<PdfStrokeAdjustment>(), Gen.Bool, Gen.SByte)
        .Sample(static (edges, hint, stroke, masks, contrast) =>
        {
            foreach (var width in new[] { (float)contrast, float.NaN, float.NegativeInfinity, float.PositiveInfinity })
            {
                var quality = PdfRenderQuality.Default with
                {
                    TextEdges = edges,
                    TextHinting = hint,
                    StrokeAdjustment = stroke,
                    GlyphMasks = masks,
                    TextContrast = contrast,
                    MinimumLineWidth = width,
                    SmoothGraphics = masks,
                    SmoothImages = !masks,
                    AreaImageReduction = masks,
                };
                var effective = float.IsFinite(width) ? Math.Clamp(width, 0, PdfRenderQuality.MaxMinimumLineWidth) : 0;
                var needsMasks = masks || hint != PdfTextHinting.None || contrast > 0 || edges == PdfTextEdges.Lcd;
                if (quality.EffectiveTextContrast != Math.Clamp((int)contrast, 0, PdfRenderQuality.MaxTextContrast)
                    || BitConverter.SingleToInt32Bits(quality.EffectiveMinimumLineWidth) != BitConverter.SingleToInt32Bits(effective)
                    || quality.UsesGlyphMasks != needsMasks || quality.NeedsDeviceMatrix != (stroke != PdfStrokeAdjustment.Off || effective > 0 || needsMasks)
                    || quality.SmoothGraphics != masks || quality.SmoothImages == masks || quality.AreaImageReduction != masks)
                {
                    return false;
                }
            }

            return true;
        });
}
