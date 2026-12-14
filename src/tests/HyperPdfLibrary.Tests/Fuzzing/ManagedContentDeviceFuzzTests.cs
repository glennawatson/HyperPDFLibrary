// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;
using HyperPdfLibrary.Tests.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the operations captured by the managed content device before rasterisation.</summary>
public sealed class ManagedContentDeviceFuzzTests
{
    /// <summary>All text rendering modes record precisely the visible fill and stroke operations they request.</summary>
    [Test]
    public void GlyphModesPreservePaint() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, hideFill, hideStroke) =>
    {
        var font = new TextTestFont(new(null), false, false);
        var glyphMatrix = Matrix3x2.CreateTranslation(seed, 0);
        var glyph = new GlyphEvent(font, 'A', "A", new(glyphMatrix, Matrix3x2.Identity, 1), 1, false);
        var space = new GlyphEvent(font, ' ', " ", default, 1, true);
        var state = new GraphicsState();
        state.Fill = state.Fill with { PaintsNothing = hideFill };
        state.Stroke = state.Stroke with { PaintsNothing = hideStroke };
        for (var mode = 0; mode < 0x08; mode++)
        {
            state.RenderMode = mode;
            using var device = new ManagedContentDevice(null, PdfRenderQuality.Default);
            device.BeginType3Glyph(font, seed);
            device.BeginMarkedContent("Span"u8, null);
            device.DrawGlyph(space, ref state);
            device.DrawGlyph(glyph, ref state);
            device.EndMarkedContent();
            device.EndType3Glyph();
            using var picture = (ManagedPicture)device.Finish();
            var fills = !hideFill && (mode & 0x03) is 0 or 0x02;
            var strokes = !hideStroke && (mode & 0x03) is 1 or 0x02;
            if (picture.Operations.Length != (fills ? 1 : 0) + (strokes ? 1 : 0)
                || (fills && (picture.Operations[0].Kind != PictureOpKind.Fill || !picture.Operations[0].IsText || picture.Operations[0].Matrix != glyphMatrix))
                || (strokes && picture.Operations[^1].Kind != PictureOpKind.Stroke))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Knockout groups and soft masks isolate painted objects without recording invisible paint.</summary>
    [Test]
    public void GroupsAndSoftMasks() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (level, luminosity, knockout) =>
    {
        var backend = new ManagedRenderBackend();
        using var device = new ManagedContentDevice(null, PdfRenderQuality.Default);
        using var child = device.CreatePictureDevice(new(0, 0, 1, 1));
        using var mask = child.Finish();
        var soft = new PdfSoftMask(mask, luminosity, new(level, level, level), null);
        var state = new GraphicsState { SoftMask = soft, Dash = new float[] { 1, 1 } };
        var group = new GroupInfo(false, knockout, 1, PdfBlendMode.Normal, soft, default, null);
        device.BeginGroup(group);
        device.Fill(PdfPath.Empty, false, ref state);
        device.Stroke(PdfPath.Empty, ref state);
        device.BeginGroup(group with { Isolated = true });
        device.EndGroup(group);
        device.EndGroup(group);
        using var before = (ManagedPicture)device.Finish();
        state.Fill = state.Fill with { PaintsNothing = true };
        state.Stroke = state.Stroke with { PaintsNothing = true };
        device.Fill(PdfPath.Empty, false, ref state);
        device.Stroke(PdfPath.Empty, ref state);
        using var after = (ManagedPicture)device.Finish();
        using var gray = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [level], 1);
        state.SoftMask = null;
        device.DrawImage(gray, true, false, ref state);
        device.DrawImage(gray, false, true, ref state);
        device.EndGroup(default);
        using var end = (ManagedPicture)device.Finish();
        var ops = before.Operations.ToArray();
        var backdrop = luminosity ? 0xFF000000U | (level * 0x010101U) : 0U;
        return before.Operations.SequenceEqual(after.Operations) && end.Operations.Length == ops.Length + 0x03 && ReferenceEquals(device.Weight, child.Weight)
            && ops.Count(o => o is { Kind: PictureOpKind.Mask, Picture: not null } && o.Color == backdrop && o.Flag == luminosity) == sizeof(uint)
            && Array.Exists(ops, static o => o.Kind == PictureOpKind.Stroke && o.Stroke.Dash.Length == sizeof(ushort))
            && Array.Exists(ops, static o => o.Replaces) == knockout;
    });

    /// <summary>A patterned mesh clips each fill or stroke separately and records background and mesh paints in order.</summary>
    [Test]
    public void MeshPatternClipsShapeAndBox() => Gen.Byte.Sample(static level =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), ManagedTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.FreeForm);
        dict.Set(KnownName.Background, FixTestHelpers.Numbers(1));
        dict.Set(KnownName.BBox, FixTestHelpers.Numbers(0, 0, 1, 1));
        var mesh = MeshBuilderFuzzTests.Parse(dict, [0, 0, 0, level, 0, 1, 0, level, 0, 0, 1, level])!;
        using var device = new ManagedContentDevice(null, PdfRenderQuality.Default);
        var state = new GraphicsState();
        var paint = new PdfPatternPaint(mesh, Matrix3x2.Identity);
        state.Fill = state.Fill with { Pattern = paint };
        state.Stroke = state.Stroke with { Pattern = paint };
        var path = new PdfPathBuilder();
        path.AddRect(new(0, 0, 1, 1));
        var box = path.Detach();
        device.Fill(box, false, ref state);
        device.Stroke(box, ref state);
        device.PaintShading(mesh, ref state);
        using var result = (ManagedPicture)device.Finish();
        var ops = result.Operations.ToArray();
        return ops.Count(static o => o.Kind == PictureOpKind.Mesh && o.Vertices is [ManagedRenderVertices]) == 0x03
            && ops.Count(static o => o.Kind == PictureOpKind.ClipStroke) == 1 && ops.Count(static o => o.Kind == PictureOpKind.Clip) == sizeof(uint)
            && ops[0] is { Kind: PictureOpKind.Fill, Color: uint.MaxValue };
    });

    /// <summary>Incomplete meshes and triangles from a different backend add no geometry to a recording.</summary>
    [Test]
    public void MeshRequiresUsableManagedTriangles() => Gen.Byte.Sample(static seed =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), SkiaTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dictionary = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.FreeForm);
        var complete = MeshBuilderFuzzTests.Parse(dictionary, [0, 0, 0, seed, 0, 1, 0, seed, 0, 0, 1, seed])!;
        var incomplete = MeshBuilderFuzzTests.Parse(dictionary, [0])!;
        var state = new GraphicsState();
        using var device = new ManagedContentDevice(null, PdfRenderQuality.Default);
        device.PaintShading(complete, ref state);
        device.PaintShading(incomplete, ref state);
        using var picture = (ManagedPicture)device.Finish();
        return picture.Operations is [{ Kind: PictureOpKind.Save }, { Kind: PictureOpKind.Mesh, Vertices: [] }, { Kind: PictureOpKind.Restore },
            { Kind: PictureOpKind.Save }, { Kind: PictureOpKind.Restore }];
    });

    /// <summary>Only a tile containing a managed picture produces a tiled fill. Other backends' images are not recorded.</summary>
    [Test]
    public void TileUsesItsPictureAndTransform() => Gen.Byte.Sample(static offset =>
    {
        var id = Matrix3x2.Identity;
        var moved = Matrix3x2.CreateTranslation(offset, 1);
        var tile = new PdfRect(0, 0, 1, 1);
        using var cell = new ManagedPicture([], default);
        using var device = new ManagedContentDevice(null, PdfRenderQuality.Default);
        using var image = new HyperPdfLibrary.Render.Skia.SkiaRenderBackend().CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [offset], 1);
        var state = new GraphicsState();
        device.DrawImage(image, false, false, ref state);
        foreach (var pattern in new[] { new PatternCell(null, image, tile, id), new PatternCell(cell, null, tile, id) })
        {
            state.Fill = state.Fill with { Pattern = new(pattern, moved) };
            device.Fill(PdfPath.Empty, false, ref state);
        }

        using var recording = (ManagedPicture)device.Finish();
        return recording.Operations is [{ Kind: PictureOpKind.Fill } fill] && ReferenceEquals(fill.Picture, cell) && fill.ShaderMatrix == moved && fill.Tile == tile;
    });

    /// <summary>Gradient operators and gradient pattern fills record the selected shader, while an incomplete shading paints nothing.</summary>
    [Test]
    public void GradientsRecordOnlyUsablePaint() => Gen.Byte.Sample(static length =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), ManagedTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.Axial);
        dict.Add(KnownName.Coords, FixTestHelpers.Numbers(0, 0, length + 1, 1));
        var value = PdfValue.FromDictionary(dict);
        var invalid = PdfShading.Parse(value, null)!;
        var fn = FixTestHelpers.Dictionary(KnownName.FunctionType, PdfValue.FromInteger(sizeof(ushort)));
        fn.Add(KnownName.Domain, FixTestHelpers.Numbers(0, 1));
        fn.Add(KnownName.N, PdfValue.FromInteger(1));
        using var device = new ManagedContentDevice(null, PdfRenderQuality.Default);
        var state = new GraphicsState();
        device.PaintShading(invalid, ref state);
        state.Fill = state.Fill with { Pattern = new(invalid, Matrix3x2.Identity) };
        device.Fill(PdfPath.Empty, true, ref state);
        dict.Add(KnownName.Function, PdfValue.FromDictionary(fn));
        var valid = PdfShading.Parse(value, null)!;
        state.Fill = state.Fill with { Pattern = new(valid, Matrix3x2.Identity) };
        device.Fill(PdfPath.Empty, true, ref state);
        device.PaintShading(valid, ref state);
        using var picture = (ManagedPicture)device.Finish();
        return picture.Operations is [{ Kind: PictureOpKind.Save }, { Kind: PictureOpKind.Fill, Shader: not null } a, { Kind: PictureOpKind.Restore },
            { Kind: PictureOpKind.Save }, { Kind: PictureOpKind.Paint } b, { Kind: PictureOpKind.Restore }] && ReferenceEquals(a.Shader, b.Shader);
    });
}
