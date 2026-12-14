// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks replay of recorded paint, layers and clipped shapes against their expected pixels.</summary>
public sealed class ManagedPictureFuzzTests
{
    /// <summary>Constant image, gradient and tile paints agree and singular shader transforms leave the page clear.</summary>
    [Test]
    public void PaintTransforms() => Gen.Byte.Sample(static level =>
    {
        var id = Matrix3x2.Identity;
        var backend = new ManagedRenderBackend();
        var color = new PdfColor(level, level, level);
        var pixel = 0xFF000000U | (level * 0x010101U);
        using var image = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [level], 1);
        using var sample = (ManagedRenderShader)backend.CreateImageShader(image, PdfShaderTileMode.Clamp, PdfShaderTileMode.Clamp, true, id);
        using var gradient = (ManagedRenderShader)backend.CreateLinearGradient(default, default, [color, color, color], [], PdfShaderTileMode.Clamp);
        using var cell = new ManagedPicture([new(PictureOpKind.Paint, id) { Color = pixel }], default);
        var period = backend.ComposeTile(cell, new(0, 0, 1, 1), 1, 1, 1);
        using var tile = (ManagedPicture)period.Picture!;
        var unit = new PictureOp(PictureOpKind.Paint, id) { Alpha = 1, ShaderMatrix = id };
        foreach (var op in new[] { unit with { Shader = sample }, unit with { Shader = gradient }, unit with { Picture = tile, Tile = period.Tile } })
        {
            using var valid = new ManagedPicture([op], default);
            using var singular = new ManagedPicture([op with { ShaderMatrix = default }], default);
            if (Pixel(valid) != pixel || Pixel(singular) != 0)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>A transferred alpha mask fades a white layer by the selected byte, even when nested in another picture.</summary>
    [Test]
    public void MaskUsesTransferTable() => Gen.Byte.Sample(static level =>
    {
        var id = Matrix3x2.Identity;
        var white = new PictureOp(PictureOpKind.Paint, id) { Color = uint.MaxValue };
        using var mask = new ManagedPicture([white], default);
        var transfer = new byte[byte.MaxValue + 1];
        transfer[^1] = level;
        using var layer = new ManagedPicture(
            [
                new(PictureOpKind.BeginLayer, id) { Alpha = 1 }, white, new(PictureOpKind.Mask, id),
                new(PictureOpKind.Mask, id) { Picture = mask, Table = transfer }, new(PictureOpKind.EndLayer, id),
            ], default);
        using var page = new ManagedPicture([new(PictureOpKind.Picture, id) { Picture = layer }], default);
        return Pixel(page) == level * 0x01010101U;
    });

    /// <summary>Stroke clipping removes paint outside the outline; saving and restoring releases the clip.</summary>
    [Test]
    public void ClippedStrokeAndRestore() => Gen.Byte.Sample(static level =>
    {
        const int side = 8;
        var id = Matrix3x2.Identity;
        var builder = new PdfPathBuilder();
        builder.MoveTo(0, 1);
        builder.LineTo(side, 1);
        var path = builder.Detach();
        var stroke = new PictureOp(PictureOpKind.ClipStroke, id) { Path = path, Stroke = new(sizeof(ushort), 0, 0, 1, default, 0) };
        var paint = new PictureOp(PictureOpKind.Paint, id) { Color = 0xFF000000U | level };
        using var picture = new ManagedPicture([new(PictureOpKind.Save, id), stroke, paint, new(PictureOpKind.Restore, id)], default);
        using var direct = new ManagedPicture([stroke with { Kind = PictureOpKind.Stroke, Color = paint.Color }], default);
        var bytes = new byte[side * side * sizeof(uint)];
        var reference = new byte[bytes.Length];
        using var session = new ManagedDrawingSession();
        return session.DrawPage(picture, null, id, new(bytes, side, side, side * sizeof(uint)), false, true)
            && session.DrawPage(direct, null, id, new(reference, side, side, side * sizeof(uint)), false, true)
            && reference.SequenceEqual(bytes) && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == paint.Color && bytes[^1] == 0;
    });

    /// <summary>Steps missing their geometry are harmless beside a culled shape and a visible fill.</summary>
    [Test]
    public void EmptyStepsLeaveVisibleGeometry() => Gen.Byte.Sample(static level =>
    {
        var id = Matrix3x2.Identity;
        var builder = new PdfPathBuilder();
        builder.AddRect(new(0, 0, 1, 1));
        var shape = builder.Detach();
        var fill = new PictureOp(PictureOpKind.Fill, id) { Path = shape, IsText = true, Color = 0xFF000000U | level };
        var ops = new List<PictureOp> { fill, fill with { Color = uint.MaxValue, Matrix = Matrix3x2.CreateTranslation(byte.MaxValue, 0) } };
        ops.Add(new((PictureOpKind)(-1 - level), id));
        ops.Add(new((PictureOpKind)(byte.MaxValue + level), id));
        foreach (var kind in new[] { PictureOpKind.Clip, PictureOpKind.ClipStroke, PictureOpKind.Fill, PictureOpKind.Stroke, PictureOpKind.Picture, PictureOpKind.Image, PictureOpKind.Mesh })
        {
            ops.Add(new(kind, id));
        }

        using var picture = new ManagedPicture([.. ops], default) { Bounds = new(0, 0, byte.MaxValue, byte.MaxValue) };
        return Pixel(picture) == fill.Color;
    });

    /// <summary>A solid mesh triangle includes the centre of its corner pixel; a second chunk without vertices does not change it.</summary>
    [Test]
    public void SolidTriangleCoversPixel() => Gen.Byte.Sample(static level =>
    {
        var tint = new PdfColor(level, level, level);
        using var triangles = new ManagedRenderVertices([new(0, 0), new(sizeof(uint), 0), new(0, sizeof(uint))], null, [tint, tint, tint]);
        using var empty = new ManagedRenderVertices([], null, []);
        var op = new PictureOp(PictureOpKind.Mesh, Matrix3x2.Identity) { Vertices = [triangles, empty], Alpha = 1 };
        using var picture = new ManagedPicture([op], default);
        return Pixel(picture) == (0xFF000000U | (level * 0x010101U));
    });

    /// <summary>Replays a picture over a single transparent pixel.</summary>
    /// <param name="picture">The recorded operations.</param>
    /// <returns>The premultiplied pixel in ARGB order.</returns>
    /// <exception cref="InvalidOperationException">The backend rejected a picture it recorded.</exception>
    private static uint Pixel(ManagedPicture picture)
    {
        using var session = new ManagedDrawingSession();
        var bytes = new byte[sizeof(uint)];
        if (!session.DrawPage(picture, null, Matrix3x2.Identity, new(bytes, 1, 1, sizeof(uint)), false, true))
        {
            throw new InvalidOperationException("The session rejected its own picture.");
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(bytes);
    }
}
