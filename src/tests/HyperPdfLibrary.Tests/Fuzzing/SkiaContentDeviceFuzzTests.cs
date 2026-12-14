// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

extern alias SkiaRenderer;

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;
using HyperPdfLibrary.Tests.Text;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the colours inside and outside actual Skia recordings with text, clipping and transparency groups.</summary>
public sealed class SkiaContentDeviceFuzzTests
{
    /// <summary>The size of the pixel surface.</summary>
    private const int Side = 16;

    /// <summary>Outlines beyond the cache capacity still draw with their own bounds and do not replace an earlier glyph.</summary>
    [Test]
    public void OutlineCachePreservesEarlyAndLateGlyphs() => Gen.Byte.Sample(
        static seed =>
    {
        using var device = new SkiaContentDevice(SKRect.Create(Side, Side));
        var font = new TextTestFont(new(null), false, false);
        var builder = new PdfPathBuilder();
        const int entries = 512;
        for (var code = 0; code <= entries + 1; code++)
        {
            var size = 1 + ((seed + code) % Side);
            builder.AddRect(new(0, 0, size, size));
            var outline = builder.Detach();
            if (device.OutlineBounds(font, code, outline) != SKRect.Create(size, size))
            {
                return false;
            }
        }

        return device.OutlineBounds(font, 0, PdfPath.Empty) == SKRect.Create(1 + (seed % Side), 1 + (seed % Side))
            && device.OutlineBounds(font, entries, PdfPath.Empty).IsEmpty;
    },
        iter: sizeof(uint));

    /// <summary>An unusable gradient cannot cover earlier paint; usable gradients stop at their shading box.</summary>
    [Test]
    public void GradientPatternsRespectMissingShadersAndBounds() => Gen.Byte.Sample(static sample =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), SkiaTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.Axial);
        dict.Add(KnownName.Coords, FixTestHelpers.Numbers(0, 0, Side, 0));
        dict.Add(KnownName.BBox, FixTestHelpers.Numbers(0, 0, (float)Side / sizeof(ushort), Side));
        var value = PdfValue.FromDictionary(dict);
        var missing = PdfShading.Parse(value, null)!;
        var function = FixTestHelpers.Dictionary(KnownName.FunctionType, PdfValue.FromInteger(sizeof(ushort)));
        function.Add(KnownName.Domain, FixTestHelpers.Numbers(0, 1));
        function.Add(KnownName.N, PdfValue.FromInteger(1));
        function.Add(KnownName.C0, FixTestHelpers.Numbers(sample / (float)byte.MaxValue));
        function.Add(KnownName.C1, function.Get(KnownName.C0));
        dict.Add(KnownName.Function, PdfValue.FromDictionary(function));
        var shading = PdfShading.Parse(value, null)!;
        dict.Set(KnownName.Coords, FixTestHelpers.Numbers(sample, sample, sample, sample));
        if (PdfShading.Parse(value, null)!.GetShader() is not null)
        {
            return false;
        }

        dict.Set(KnownName.Coords, FixTestHelpers.Numbers(0, 0, Side, 0));
        foreach (var paint in new[] { false, true })
        {
            using var device = new SkiaContentDevice(SKRect.Create(Side, Side));
            var state = new GraphicsState();
            var builder = new PdfPathBuilder();
            builder.AddRect(new(0, 0, Side, Side));
            var shape = builder.Detach();
            foreach (var current in new[] { shading, missing })
            {
                state.Fill = state.Fill with { Pattern = new(current, Matrix3x2.Identity) };
                state.Stroke = state.Stroke with { Pattern = state.Fill.Pattern };
                if (paint)
                {
                    device.PaintShading(current, ref state);
                }
                else
                {
                    device.Fill(shape, false, ref state);
                    device.Stroke(shape, ref state);
                    state.Ctm = Matrix3x2.CreateScale(0);
                    device.Fill(shape, false, ref state);
                    device.Stroke(shape, ref state);
                    state.Ctm = Matrix3x2.Identity;
                }
            }

            using var result = (SkiaRenderPicture)device.Finish();
            using var pixels = new SKBitmap(Side, Side);
            using var canvas = new SKCanvas(pixels);
            canvas.Clear(SKColors.Red);
            result.Native.Playback(canvas);
            if (pixels.GetPixel(1, 1) != new SKColor(sample, sample, sample) || pixels.GetPixel(Side - 1, 1) != SKColors.Red)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>A subpixel stroke remains visible without multiplying opacity where the hairline and body overlap.</summary>
    [Test]
    public void ThinStrokesCompositeOnce() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (amount, known, multiply) =>
    {
        const float half = 0.5F;
        var bounds = SKRect.Create(Side, Side);
        foreach (var opacity in new[] { byte.MaxValue, (byte)(1 + (amount / sizeof(ushort))) })
        {
            var quality = new PdfRenderQuality { SmoothGraphics = false };
            using var device = SkiaContentDevice.Rent(new(0), bounds, null, new PdfPictureStyle(quality, known ? Matrix3x2.CreateScale(1 + (amount & 1)) : null));
            var state = new GraphicsState
            {
                LineWidth = half, LineJoin = amount % 0x03, LineCap = amount % 0x03, StrokeAlpha = opacity / (float)byte.MaxValue,
                BlendMode = multiply ? PdfBlendMode.Multiply : PdfBlendMode.Normal,
            };
            var path = new PdfPathBuilder();
            path.MoveTo(0, 1 + half);
            path.LineTo(Side, 1 + half);
            device.Stroke(path.Detach(), ref state);
            using var result = (SkiaRenderPicture)device.Finish();
            using var pixels = new SKBitmap(Side, Side);
            using var canvas = new SKCanvas(pixels);
            canvas.Clear(SKColors.Transparent);
            result.Native.Playback(canvas);
            if (pixels.GetPixel(Side / sizeof(ushort), 1).Alpha != opacity || pixels.GetPixel(1, Side - 1).Alpha != 0)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>An abandoned nested group leaves neither its clip nor its paint in the next recording on the same device.</summary>
    [Test]
    public void ReusedDeviceDropsOpenGroups() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (blue, isolated) =>
    {
        var slots = new SkiaRenderer::HyperPdfLibrary.Rendering.ReusableSlots<SkiaContentDevice>(1);
        var bounds = SKRect.Create(Side, Side);
        var rect = new PdfRect(0, 0, Side, Side);
        var group = new GroupInfo(isolated, true, 1, PdfBlendMode.Normal, null, rect, null);
        var builder = new PdfPathBuilder();
        builder.AddRect(rect);
        var path = builder.Detach();
        var state = new GraphicsState { Fill = ColorState.Black with { Rgb = blue } };
        var abandoned = SkiaContentDevice.Rent(slots, bounds, null);
        abandoned.BeginGroup(group);
        abandoned.BeginGroup(group with { Bounds = default });
        abandoned.Fill(path, false, ref state);
        abandoned.Dispose();
        abandoned.Dispose();
        using var fresh = SkiaContentDevice.Rent(slots, bounds, null, new PdfPictureStyle(PdfRenderQuality.Default, Matrix3x2.Identity));
        if (!ReferenceEquals(abandoned, fresh))
        {
            return false;
        }

        using var nested = fresh.CreatePictureDevice(rect);
        fresh.Save();
        builder.AddRect(new(0, 0, 1, 1));
        fresh.Clip(builder.Detach(), false, Matrix3x2.Identity);
        fresh.EndGroup(group);
        fresh.BeginGroup(group);
        fresh.BeginGroup(group);
        fresh.Fill(path, false, ref state);
        fresh.EndGroup(group);
        fresh.EndGroup(group);
        fresh.Restore();
        using var result = (SkiaRenderPicture)fresh.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.White);
        result.Native.Playback(canvas);
        var inside = pixels.GetPixel(0, 0);
        var outside = pixels.GetPixel(1, 1);
        if (inside != new SKColor(0, 0, blue) || outside != SKColors.White)
        {
            throw new InvalidOperationException($"Expected blue {blue} inside the clip and white outside; got {inside} and {outside}.");
        }

        return true;
    });

    /// <summary>A mesh paints only its triangle. Pattern fills also respect the shading box, and incomplete mesh data does not obscure earlier paint.</summary>
    [Test]
    public void MeshPatternAndShadingAgree() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (level, clipped) =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), SkiaTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.FreeForm);
        if (clipped)
        {
            dict.Add(KnownName.BBox, FixTestHelpers.Numbers(0, 0, (float)Side / sizeof(ushort), Side));
        }

        dict.Add(KnownName.AntiAlias, PdfValue.FromBoolean(true));
        var shading = MeshBuilderFuzzTests.Parse(dict, [0, 0, 0, level, 0, Side, 0, level, 0, 0, Side, level])!;
        var broken = MeshBuilderFuzzTests.Parse(dict, [0])!;
        var rect = new PdfPathBuilder();
        rect.AddRect(new(0, 0, Side, Side));
        var path = rect.Detach();
        foreach (var usePattern in new[] { false, true })
        {
            using var device = new SkiaContentDevice(SKRect.Create(Side, Side));
            var state = new GraphicsState();
            foreach (var mesh in new[] { shading, broken })
            {
                if (usePattern)
                {
                    var paint = new PdfPatternPaint(mesh, Matrix3x2.Identity);
                    state.Fill = state.Fill with { Pattern = paint };
                    state.Stroke = state.Stroke with { Pattern = paint };
                    device.Fill(path, false, ref state);
                    device.Stroke(path, ref state);
                }
                else
                {
                    device.PaintShading(mesh, ref state);
                }
            }

            using var picture = (SkiaRenderPicture)device.Finish();
            using var pixels = new SKBitmap(Side, Side);
            using var canvas = new SKCanvas(pixels);
            canvas.Clear(SKColors.Transparent);
            picture.Native.Playback(canvas);
            var color = new SKColor(level, level, level);
            if (pixels.GetPixel(1, 1) != color || pixels.GetPixel(Side - 1, Side - 1).Alpha != 0
                || pixels.GetPixel(Side - sizeof(uint), 1) != (clipped ? SKColor.Empty : color))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>A Type 3 stencil paints the current colour, including when its mask is reused; a clipped-away image never changes a pixel.</summary>
    [Test]
    public void Type3ImagesReuseCoverage() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (blue, useMasks) =>
    {
        var font = new TextTestFont(new(null), false, false);
        var state = new GraphicsState { Ctm = Matrix3x2.CreateScale(Side), Fill = ColorState.Black with { Rgb = blue } };
        var backend = new SkiaRenderBackend();
        using var image = backend.CreateImage(new(1, 1, [byte.MaxValue], true, false, PdfImageCodec.None))!;
        using var other = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [(byte)~blue], 1);
        var quality = new PdfRenderQuality { GlyphMasks = useMasks };
        var bounds = SKRect.Create(Side, Side);
        var masks = new SkiaGlyphMasks();
        using var device = SkiaContentDevice.Rent(new(0), bounds, null, new(quality, Matrix3x2.Identity), masks);
        device.DrawImage(image, true, false, ref state);
        var group = new GroupInfo(true, false, 1, PdfBlendMode.Normal, null, new(0, 0, Side, Side), null);
        foreach (var smooth in new[] { true, false })
        {
            device.BeginType3Glyph(font, blue);
            device.DrawImage(image, true, smooth, ref state);
            state.FillAlpha = 0;
            state.Fill = state.Fill with { Rgb = uint.MaxValue };
            device.DrawImage(image, true, smooth, ref state);
            state.BlendMode = PdfBlendMode.Multiply;
            device.BeginGroup(group);
            device.DrawImage(image, true, smooth, ref state);
            device.EndGroup(group);
            state.FillAlpha = 1;
            state.BlendMode = PdfBlendMode.Normal;
            state.Fill = state.Fill with { Rgb = blue };
            device.EndType3Glyph();
        }

        state.Ctm = Matrix3x2.CreateTranslation(Side + Side, Side + Side);
        device.DrawImage(other, false, false, ref state);
        using var result = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.White);
        result.Native.Playback(canvas);
        return pixels.GetPixel(Side / sizeof(ushort), Side / sizeof(ushort)) == new SKColor(0, 0, blue);
    });

    /// <summary>Fitted lines and rectangles cover their centres without filling the rectangle interior.</summary>
    [Test]
    public void FittedLinesAndRectangles() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (green, fitted) =>
    {
        var quality = new PdfRenderQuality { StrokeAdjustment = fitted ? PdfStrokeAdjustment.Always : PdfStrokeAdjustment.Off };
        var bounds = SKRect.Create(Side, Side);
        using var device = SkiaContentDevice.Rent(new(0), bounds, null, new(quality, Matrix3x2.Identity), null);
        var builder = new PdfPathBuilder();
        builder.AddRect(new(1, 1, Side - 1, Side - 1));
        var box = builder.Detach();
        var state = new GraphicsState { LineWidth = sizeof(ushort), Stroke = ColorState.Black with { Rgb = (uint)green << 0x08 } };
        device.Stroke(box, ref state);
        builder.MoveTo(0, 1);
        builder.LineTo(Side, 1);
        device.Stroke(builder.Detach(), ref state);
        builder.MoveTo(0, 0);
        builder.LineTo(1, 1);
        device.Stroke(builder.Detach(), ref state);
        state.Ctm = Matrix3x2.CreateRotation(1) * Matrix3x2.CreateTranslation(Side + Side, Side + Side);
        device.Stroke(box, ref state);
        builder.MoveTo(0, 0);
        builder.LineTo(Side, 0);
        builder.LineTo(0, Side);
        builder.Close();
        device.Stroke(builder.Detach(), ref state);
        device.Fill(box, false, ref state);
        state.Ctm = Matrix3x2.Identity;
        state.Dash = new float[] { 1, 1 };
        device.Stroke(box, ref state);
        using var result = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.White);
        result.Native.Playback(canvas);
        const int middle = Side / sizeof(ushort);
        return pixels.GetPixel(middle, 1) == new SKColor(0, green, 0) && pixels.GetPixel(middle, middle) == SKColors.White;
    });

    /// <summary>Colour at the centre of an outlined glyph is determined by text fill mode, including when its mask is reused.</summary>
    [Test]
    public void GlyphModeDeterminesInteriorCoverage() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (blue, invisibleFill, invisibleStroke) =>
    {
        var font = new TextTestFont(new(null), false, false);
        var placement = new GlyphPlacement(Matrix3x2.CreateScale(Side / TextTestFont.Em), Matrix3x2.Identity, 1);
        var glyph = new GlyphEvent(font, 'A', "A", placement, 1, false);
        var space = new GlyphEvent(font, ' ', " ", placement, 1, true);
        var masks = new SkiaGlyphMasks();
        var quality = new PdfRenderQuality { GlyphMasks = true };
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        var state = new GraphicsState { Fill = ColorState.Black with { Rgb = blue, PaintsNothing = invisibleFill }, Stroke = ColorState.Black with { PaintsNothing = invisibleStroke } };
        for (var mode = 0; mode < 0x08; mode++)
        {
            state.RenderMode = mode;
            using var device = SkiaContentDevice.Rent(new(0), SKRect.Create(Side, Side), null, new(quality, Matrix3x2.Identity), masks);
            device.BeginMarkedContent("Span"u8, null);
            device.BeginType3Glyph(font, blue);
            device.DrawGlyph(space, ref state);
            device.DrawGlyph(glyph, ref state);
            var group = new GroupInfo(true, false, 1, PdfBlendMode.Normal, null, new(0, 0, Side, Side), null);
            device.BeginGroup(group);
            state.BlendMode = PdfBlendMode.Multiply;
            state.FillAlpha = 0;
            device.DrawGlyph(glyph, ref state);
            device.EndGroup(group);
            state.BlendMode = PdfBlendMode.Normal;
            state.FillAlpha = 1;
            device.EndType3Glyph();
            device.EndType3Glyph();
            device.EndMarkedContent();
            using var result = (SkiaRenderPicture)device.Finish();
            canvas.Clear(SKColors.White);
            result.Native.Playback(canvas);
            var fills = !invisibleFill && (mode & 0x03) is 0 or 0x02;
            if (pixels.GetPixel(sizeof(uint), sizeof(uint)) != (fills ? new SKColor(0, 0, blue) : SKColors.White)
                || pixels.GetPixel(Side - 1, Side - 1) != SKColors.White || device.RetainsPaths)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>A masked glyph uses its outline and the current clip after a device has drawn and cached an unmasked glyph.</summary>
    [Test]
    public void MaskedGlyphKeepsClipAfterRecycling() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (blue, isolated) =>
    {
        var pool = new SkiaRenderer::HyperPdfLibrary.Rendering.ReusableSlots<SkiaContentDevice>(1);
        var font = new TextTestFont(new(null), false, false);
        var placement = new GlyphPlacement(Matrix3x2.CreateScale(Side / TextTestFont.Em), Matrix3x2.Identity, 1);
        var glyph = new GlyphEvent(font, 'A', "A", placement, 1, false);
        var bounds = SKRect.Create(Side, Side);
        var masks = new SkiaGlyphMasks();
        var style = new PdfPictureStyle(new PdfRenderQuality { GlyphMasks = true }, Matrix3x2.Identity);
        var state = new GraphicsState();
        using (var initial = SkiaContentDevice.Rent(pool, bounds, null, style, masks))
        {
            initial.DrawGlyph(glyph, ref state);
        }

        var rect = new PdfRect(0, 0, Side, Side);
        using var device = SkiaContentDevice.Rent(pool, bounds, null, style, masks);
        using var maskDevice = device.CreatePictureDevice(rect);
        var builder = new PdfPathBuilder();
        builder.AddRect(rect);
        var full = builder.Detach();
        maskDevice.Fill(full, false, ref state);
        using var mask = maskDevice.Finish();
        var soft = new PdfSoftMask(mask, false, PdfColor.Black, null);
        var group = new GroupInfo(isolated, true, 1, PdfBlendMode.Normal, soft, default, null);
        device.BeginGroup(group);
        var child = group with { Bounds = rect, SoftMask = null };
        device.BeginGroup(child);
        state.Fill = state.Fill with { Rgb = blue };
        state.SoftMask = soft;
        device.Fill(PdfPath.Empty, false, ref state);
        device.DrawGlyph(glyph, ref state);
        device.Stroke(full, ref state);
        device.EndGroup(child);
        device.EndGroup(group);
        using var result = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.White);
        result.Native.Playback(canvas);
        return pixels.GetPixel(sizeof(uint), sizeof(uint)) == new SKColor(0, 0, blue)
            && pixels.GetPixel(Side - sizeof(uint), Side - sizeof(uint)) == SKColors.White;
    });

    /// <summary>A constant mesh is clipped to its shading box, leaving the background colour elsewhere inside the path.</summary>
    [Test]
    public void MeshPatternsRespectBackgroundAndBounds() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (gray, bounded) =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), SkiaTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.FreeForm);
        if (bounded)
        {
            dict.Set(KnownName.BBox, FixTestHelpers.Numbers(0, 0, sizeof(uint), sizeof(uint)));
        }

        dict.Set(KnownName.Background, FixTestHelpers.Numbers(1));
        var shading = MeshBuilderFuzzTests.Parse(dict, [0, 0, 0, gray, 0, Side, 0, gray, 0, 0, Side, gray])!;
        using var device = new SkiaContentDevice(SKRect.Create(Side, Side));
        var state = new GraphicsState();
        var pattern = new PdfPatternPaint(shading, Matrix3x2.Identity);
        state.Fill = state.Fill with { Pattern = pattern };
        state.Stroke = state.Stroke with { Pattern = pattern };
        var builder = new PdfPathBuilder();
        builder.AddRect(new(0, 0, Side, Side));
        var path = builder.Detach();
        device.Fill(path, false, ref state);
        device.Stroke(path, ref state);
        device.PaintShading(shading, ref state);
        using var result = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.Transparent);
        result.Native.Playback(canvas);
        var expected = new SKColor(gray, gray, gray);
        return pixels.GetPixel(1, 1) == expected && pixels.GetPixel(Side / sizeof(ushort), 1) == (bounded ? SKColors.White : expected)
            && pixels.GetPixel(Side - sizeof(ushort), Side - sizeof(ushort)) == SKColors.White;
    });

    /// <summary>Function-shaded triangles convert colour through the sampled ramp rather than a per-vertex colour.</summary>
    [Test]
    public void FunctionShadedMeshUsesItsRamp() => Gen.Byte.Sample(static gray =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), SkiaTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.FreeForm);
        var function = FixTestHelpers.Dictionary(KnownName.FunctionType, PdfValue.FromInteger(sizeof(ushort)));
        function.Add(KnownName.Domain, FixTestHelpers.Numbers(0, 1));
        function.Add(KnownName.N, PdfValue.FromInteger(1));
        function.Add(KnownName.C0, FixTestHelpers.Numbers(gray / (float)byte.MaxValue));
        function.Add(KnownName.C1, function.Get(KnownName.C0));
        dict.Set(KnownName.Function, PdfValue.FromDictionary(function));
        var shading = MeshBuilderFuzzTests.Parse(dict, [0, 0, 0, 0, 0, Side, 0, gray, 0, 0, Side, byte.MaxValue])!;
        using var device = new SkiaContentDevice(SKRect.Create(Side, Side));
        var state = new GraphicsState();
        device.PaintShading(shading, ref state);
        using var picture = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.Transparent);
        picture.Native.Playback(canvas);
        return pixels.GetPixel(1, 1) == new SKColor(gray, gray, gray) && pixels.GetPixel(Side - 1, Side - 1).Alpha == 0;
    });

    /// <summary>Image tiles, recorded tiles and the direct copy fallback all preserve a uniform cell and its opacity.</summary>
    [Test]
    public void TiledPaintUsesItsOwnCoordinates() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (red, raster) =>
    {
        var style = new PdfPictureStyle(new PdfRenderQuality { GlyphMasks = true }, Matrix3x2.Identity);
        using var device = SkiaContentDevice.Rent(new(0), SKRect.Create(Side, Side), null, style, new());
        var state = new GraphicsState { Fill = ColorState.Black with { Rgb = (uint)red << 0x10 } };
        var font = new TextTestFont(new(null), false, false);
        var placement = new GlyphPlacement(Matrix3x2.CreateScale(Side / TextTestFont.Em), Matrix3x2.Identity, 1);
        device.DrawGlyph(new(font, 'A', "A", placement, 1, false), ref state);
        var builder = new PdfPathBuilder();
        var box = new PdfRect(0, 0, 1, 1);
        using var child = device.CreatePictureDevice(box);
        builder.AddRect(box);
        child.Fill(builder.Detach(), false, ref state);
        using var cell = child.Finish();
        var backend = new SkiaRenderBackend();
        using var image = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Bgra8888), [0, 0, red, byte.MaxValue], sizeof(uint));
        var tile = new PatternCell(raster ? null : cell, raster ? image : null, box, Matrix3x2.Identity);
        builder.AddRect(new(0, 0, Side, Side));
        var path = builder.Detach();
        builder.MoveTo(0, 0);
        builder.LineTo(Side, 0);
        var line = builder.Detach();
        const int transforms = 65;
        for (var i = 0; i <= transforms; i++)
        {
            var pattern = new PdfPatternPaint(tile, Matrix3x2.CreateTranslation(i, 0));
            state.Fill = state.Fill with { Pattern = pattern };
            state.Stroke = state.Stroke with { Pattern = pattern };
            state.LineWidth = i & 1;
            device.Fill(path, false, ref state);
            device.Stroke(line, ref state);
        }

        using var result = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.White);
        result.Native.Playback(canvas);
        return pixels.GetPixel(1, 1) == new SKColor(red, 0, 0) && pixels.GetPixel(Side - 1, Side - 1) == new SKColor(red, 0, 0);
    });

    /// <summary>A dense picture tile repeats through its shader when the copy budget is exhausted.</summary>
    [Test]
    public void DenseTileRepeatsAndEmptyTilesPaintNothing() => Gen.Byte.Sample(static red =>
    {
        const float period = 0.25F;
        var bounds = new PdfRect(0, 0, Side, Side);
        using var device = new SkiaContentDevice(SKRect.Create(Side, Side));
        using var child = device.CreatePictureDevice(bounds);
        var builder = new PdfPathBuilder();
        builder.AddRect(bounds);
        var shape = builder.Detach();
        var state = new GraphicsState { Fill = ColorState.Black with { Rgb = (uint)red << 0x10 } };
        child.Fill(shape, false, ref state);
        using var colored = child.Finish();
        using var blank = device.CreatePictureDevice(bounds);
        using var transparent = blank.Finish();
        var dense = new PatternCell(colored, null, new(0, 0, period, period), Matrix3x2.Identity);
        state.Fill = state.Fill with { Pattern = new(dense, Matrix3x2.Identity) };
        device.Fill(shape, false, ref state);
        foreach (var box in new[] { bounds, bounds with { Right = 0 }, bounds with { Bottom = 0 } })
        {
            var cell = dense with { Tile = box, Picture = transparent };
            foreach (var matrix in new[] { Matrix3x2.Identity, default })
            {
                state.Fill = state.Fill with { Pattern = new(cell, matrix) };
                state.Stroke = state.Stroke with { Pattern = state.Fill.Pattern };
                state.LineWidth = 0;
                device.Fill(shape, false, ref state);
                device.Stroke(shape, ref state);
            }
        }

        foreach (var matrix in new[] { Matrix3x2.Identity, default })
        {
            state.Ctm = matrix;
            foreach (var empty in new[] { new PdfPatternPaint(dense with { Picture = null }, Matrix3x2.Identity), new PdfPatternPaint((PatternCell)null!, Matrix3x2.Identity) })
            {
                state.Fill = state.Fill with { Pattern = empty };
                device.Fill(shape, false, ref state);
            }
        }

        using var picture = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.White);
        picture.Native.Playback(canvas);
        return pixels.GetPixel(1, 1) == new SKColor(red, 0, 0) && pixels.GetPixel(Side - 1, Side - 1) == new SKColor(red, 0, 0);
    });

    /// <summary>The transfer function maps the final coverage of both luminosity and alpha masks.</summary>
    [Test]
    public void SoftMaskTransferMapsOpaqueCoverage() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (alpha, luminosity) =>
    {
        using var device = new SkiaContentDevice(SKRect.Create(Side, Side));
        var bounds = new PdfRect(0, 0, Side, Side);
        using var maskDevice = device.CreatePictureDevice(bounds);
        var shape = new PdfPathBuilder();
        shape.AddRect(bounds);
        var rect = shape.Detach();
        var state = new GraphicsState { Fill = ColorState.Black with { Rgb = 0xFFFFFF } };
        maskDevice.Fill(rect, false, ref state);
        using var mask = maskDevice.Finish();
        var values = new byte[byte.MaxValue + 1];
        values[^1] = alpha;
        state.SoftMask = new(mask, luminosity, PdfColor.Black, values);
        device.Fill(rect, false, ref state);
        using var result = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.Transparent);
        result.Native.Playback(canvas);
        return pixels.GetPixel(1, 1).Alpha == alpha;
    });

    /// <summary>A fully opaque mask preserves the group's interior colour, whether it is applied as luminosity or alpha.</summary>
    [Test]
    public void MaskedKnockoutChildKeepsItsPaint() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (green, luminosity, transfer) =>
    {
        using var device = new SkiaContentDevice(SKRect.Create(Side, Side));
        var rect = new PdfRect(0, 0, Side, Side);
        using var child = device.CreatePictureDevice(rect);
        var state = new GraphicsState { Fill = ColorState.Black with { Rgb = 0xFFFFFF } };
        var builder = new PdfPathBuilder();
        builder.AddRect(rect);
        var full = builder.Detach();
        child.Fill(full, false, ref state);
        using var mask = child.Finish();
        var table = transfer ? Enumerable.Range(0, byte.MaxValue + 1).Select(static i => (byte)i).ToArray() : null;
        var soft = new PdfSoftMask(mask, luminosity, new(green, green, green), table);
        var group = new GroupInfo(true, true, 1, PdfBlendMode.Normal, null, rect, null);
        state.Fill = state.Fill with { Rgb = (uint)green << 0x08 };
        device.BeginGroup(group);
        var masked = group with { Isolated = false, Knockout = false, SoftMask = soft };
        device.BeginGroup(masked);
        device.Save();
        device.Clip(full, false, Matrix3x2.Identity);
        builder.MoveTo(0, 0);
        builder.LineTo(Side, 0);
        builder.LineTo(0, Side);
        builder.Close();
        var triangle = builder.Detach();
        device.Clip(triangle, true, Matrix3x2.Identity);
        device.Fill(full, false, ref state);
        state.SoftMask = soft;
        device.Fill(triangle, false, ref state);
        device.Restore();
        device.EndGroup(masked);
        device.EndGroup(group);
        using var result = (SkiaRenderPicture)device.Finish();
        using var pixels = new SKBitmap(Side, Side);
        using var canvas = new SKCanvas(pixels);
        canvas.Clear(SKColors.White);
        result.Native.Playback(canvas);
        return pixels.GetPixel(1, 1) == new SKColor(0, green, 0) && pixels.GetPixel(Side - 1, Side - 1) == SKColors.White;
    });
}
