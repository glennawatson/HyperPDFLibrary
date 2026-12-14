// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks compositing, mask transfer and clipping with an owned pixel surface.</summary>
public sealed class RasterCanvasFuzzTests
{
    /// <summary>The raster side allows interior, boundary and outside pixels.</summary>
    private const int Side = 8;

    /// <summary>A pair of upright edges forms a rectangular clip only when its endpoints match in reverse order.</summary>
    [Test]
    public void ClipSidesMustMatchAtBothEnds() => Gen.Byte.Sample(static seed =>
    {
        var extent = seed + Side;
        using var edges = new EdgeList();
        foreach (var start in new[] { 0, 1 })
        {
            foreach (var end in new[] { extent, extent - 1 })
            {
                edges.Clear();
                edges.Add(0, 0, 0, extent);
                edges.Add(1, end, 1, start);
                var match = start == 0 && end == extent;
                if (RasterCanvas.TryGetPixelRectangle(edges, out var rect) != match || (match && rect != new PixelRect(0, 0, 1, extent)))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>An outward horizontal segment followed back to the rectangle has no area and cannot enlarge its clip.</summary>
    [Test]
    public void HorizontalDetourDoesNotWidenClip() => Gen.Byte.Sample(static seed =>
    {
        var width = 1 + (seed % (Side - 1));
        var shape = new PdfPathBuilder();
        shape.MoveTo(0, 0);
        shape.LineTo(Side, 0);
        shape.LineTo(width, 0);
        shape.LineTo(width, 1);
        shape.LineTo(0, 1);
        shape.Close();
        using var layer = new RasterLayer();
        layer.Resize(Side, Side);
        layer.Fill(0);
        using var canvas = new RasterCanvas();
        canvas.Begin(layer);
        canvas.ClipPath(shape.Detach(), true, Matrix3x2.Identity);
        canvas.FillClip(new(uint.MaxValue, RasterShaderKind.None));
        return !layer.Row(0)[..width].ContainsAnyExcept(uint.MaxValue) && !layer.Row(0)[width..].ContainsAnyExcept(0U);
    });

    /// <summary>Mask opacity, brightness and a transfer table fade precisely the pixels inside the clip.</summary>
    [Test]
    public void MasksRespectClipAndTransfer() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, luminosity) =>
    {
        using var canvas = new RasterCanvas();
        using var layer = new RasterLayer();
        layer.Resize(Side, Side);
        canvas.Begin(layer);
        canvas.EndLayer();
        canvas.EndMask(luminosity, null);
        var path = new PdfPathBuilder();
        path.AddRect(new(1, 1, Side - 1, Side - 1));
        canvas.Save();
        canvas.ClipPath(path.Detach(), false, Matrix3x2.Identity);
        var backdrop = luminosity ? 0xFF000000U | (value * 0x010101U) : (uint)value << 0x18;
        var inverse = Enumerable.Range(0, byte.MaxValue + 1).Select(static x => (byte)(byte.MaxValue - x)).ToArray();
        foreach (var table in new[] { null, inverse })
        {
            layer.Fill(uint.MaxValue);
            canvas.BeginMask(backdrop);
            if (!canvas.IsInLayer)
            {
                return false;
            }

            canvas.EndMask(luminosity, table);
            var mapped = table is null ? value : inverse[value];
            if (canvas.IsInLayer || layer.Row(1)[1] != mapped * 0x01010101U || layer.Row(0)[0] != uint.MaxValue)
            {
                return false;
            }
        }

        canvas.ClipPath(PdfPath.Empty, false, Matrix3x2.Identity);
        canvas.BeginMask(0);
        canvas.EndMask(luminosity, inverse);
        canvas.BeginLayer(1, false, PdfBlendMode.Normal, false);
        canvas.EndLayer();
        canvas.Restore();
        return canvas.ClipBounds == new PixelRect(0, 0, Side, Side) && layer.Row(0)[0] == uint.MaxValue;
    });

    /// <summary>A reused glyph mask agrees with the uncached outline on aligned origins, through a clip and with alternate paint.</summary>
    [Test]
    public void KeptGlyphsMatchShapeCoverage() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, clipped, sharp) =>
    {
        var table = sharp ? CoverageTables.Sharp : null;
        var shape = new PdfPathBuilder();
        shape.AddRect(new(0, 0, Side - 1, 1));
        shape.AddRect(new(1, Side - 1, Side, Side));
        var glyph = shape.Detach();
        shape.MoveTo(0, 0);
        shape.LineTo(Side, 1);
        shape.LineTo(0, Side);
        shape.Close();
        var clip = shape.Detach();
        using var canvas = new RasterCanvas();
        using var layer = new RasterLayer();
        layer.Resize(Side, Side);
        canvas.Begin(layer);
        if (clipped)
        {
            canvas.ClipPath(clip, true, Matrix3x2.Identity);
        }

        foreach (var blend in new[] { PdfBlendMode.Normal, PdfBlendMode.Multiply })
        {
            var paint = new RasterPaint(0xFF000000U | seed, RasterShaderKind.None) { Blend = blend };
            foreach (var scale in new[] { Vector2.One, new(0x100, 1), new(1, 0x100), new(sizeof(uint), 1) })
            {
                foreach (var origin in new[] { Vector2.Zero, Vector2.One, new(-Side, 0), new(int.MaxValue, 0), new(0, int.MaxValue) })
                {
                    var matrix = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(origin);
                    canvas.Style = default(RasterStyle) with { TextTable = table };
                    layer.Fill(uint.MaxValue);
                    canvas.FillText(glyph, matrix, paint);
                    var expected = layer.OwnedPixels.ToArray();
                    canvas.Style = canvas.Style with { Masks = true };
                    layer.Fill(uint.MaxValue);
                    canvas.FillText(glyph, matrix, paint);
                    canvas.FillText(PdfPath.Empty, matrix, paint);
                    if (!layer.OwnedPixels.SequenceEqual(expected))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    });

    /// <summary>LCD text has fully covered centre pixels, leaves the gap between rectangles clear and falls back to grey inside a layer.</summary>
    [Test]
    public void LcdGlyphsKeepCentreAndGap() => Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (clipped, sharp, seed) =>
    {
        using var canvas = new RasterCanvas();
        using var layer = new RasterLayer();
        layer.Resize(Side, Side);
        canvas.Begin(layer);
        canvas.Style = default(RasterStyle) with { Lcd = true, TextTable = sharp ? CoverageTables.Sharp : null };
        var shape = new PdfPathBuilder();
        if (clipped)
        {
            shape.AddRect(new(-OrderedDither.Centre, -1, Side, Side));
            canvas.ClipPath(shape.Detach(), false, Matrix3x2.Identity);
        }

        shape.AddRect(new(1, 0, Side - 1, 1));
        shape.AddRect(new(1, Side - 1, Side - 1, Side));
        var glyph = shape.Detach();
        var paint = new RasterPaint(0xFF000000U | seed, RasterShaderKind.None);
        foreach (var grouped in new[] { false, true })
        {
            layer.Fill(0);
            if (grouped)
            {
                canvas.BeginLayer(1, false, PdfBlendMode.Normal, false);
            }

            canvas.FillText(PdfPath.Empty, Matrix3x2.Identity, paint);
            canvas.FillText(glyph, Matrix3x2.CreateTranslation(Side, Side), paint);
            canvas.FillText(glyph, Matrix3x2.Identity, paint);
            if (grouped)
            {
                canvas.EndLayer();
            }

            if (layer.Row(0)[Side / sizeof(ushort)] != paint.Color || layer.Row(Side - 1)[Side / sizeof(ushort)] != paint.Color || layer.Row(1).ContainsAnyExcept(0U))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Replacement keeps untouched pixels, isolated source-over blends opacity, and backdrop layers interpolate.</summary>
    [Test]
    public void GroupAlphaAndReplacement() => Gen.Byte.Sample(static level =>
    {
        using var canvas = new RasterCanvas();
        using var layer = new RasterLayer();
        layer.Resize(Side, Side);
        canvas.Begin(layer);
        foreach (var opacity in new[] { level, byte.MaxValue })
        {
            foreach (var backdrop in new[] { false, true })
            {
                foreach (var replaces in new[] { false, true })
                {
                    layer.Fill(uint.MaxValue);
                    canvas.BeginLayer(opacity / (float)byte.MaxValue, backdrop, PdfBlendMode.Normal, replaces);
                    canvas.FillUnitSquare(Matrix3x2.Identity, new(0xFF000000U, RasterShaderKind.None));
                    canvas.EndLayer();
                    var expected = replaces ? (uint)opacity << 0x18 : 0xFF000000U | ((byte.MaxValue - (uint)opacity) * 0x010101U);
                    var outside = backdrop && replaces ? opacity * 0x01010101U : uint.MaxValue;
                    if (layer.Row(0)[0] != expected || layer.Row(1)[1] != outside)
                    {
                        return false;
                    }
                }
            }
        }

        layer.Fill(uint.MaxValue);
        canvas.BeginLayer(1, false, PdfBlendMode.Multiply, false);
        canvas.FillClip(new(0xFF000000U, RasterShaderKind.None));
        canvas.EndLayer();
        return !layer.OwnedPixels.ContainsAnyExcept(0xFF000000U);
    });
}
