// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks session output in caller-owned memory and the boundaries between drawing backends.</summary>
public sealed class ManagedDrawingSessionFuzzTests
{
    /// <summary>Two clear pixels followed by their untouched padding bytes.</summary>
    private static readonly byte[] ClearRows = [0, 0, 0, 0, byte.MaxValue, 0, 0, 0, 0, byte.MaxValue];

    /// <summary>Image rows, annotation overlays and grayscale conversion leave stride padding alone.</summary>
    [Test]
    public void PageAndImagePixels() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (r, g, b) =>
    {
        const int stride = sizeof(uint) + 1;
        var backend = new ManagedRenderBackend();
        using var session = new ManagedDrawingSession();
        var bytes = Enumerable.Repeat(byte.MaxValue, stride * sizeof(ushort)).ToArray();
        var target = new ManagedRenderTarget(bytes, 1, sizeof(ushort), stride);
        using var image = backend.CreateImage(new(1, 1, PdfImagePixelFormat.Rgb888x), [r, g, b, 0], sizeof(uint));
        const int redShift = 16;
        const int greenShift = 8;
        var paint = new PictureOp(PictureOpKind.Paint, Matrix3x2.Identity) { Color = 0xFF000000U | ((uint)r << redShift) | ((uint)g << greenShift) | b };
        using var content = new ManagedPicture([], default);
        using var overlay = new ManagedPicture([paint], default);
        if (!session.DrawImage(image, target.Tile) || !bytes.SequenceEqual(new byte[] { b, g, r, byte.MaxValue, byte.MaxValue, b, g, r, byte.MaxValue, byte.MaxValue }))
        {
            return false;
        }

        const int redWeight = 77;
        const int greenWeight = 150;
        const int blueWeight = 29;
        var gray = (byte)(((r * redWeight) + (g * greenWeight) + (b * blueWeight)) >> greenShift);
        if (!session.DrawPage(content, overlay, Matrix3x2.Identity, target, true)
            || !bytes.SequenceEqual(new byte[] { gray, gray, gray, byte.MaxValue, byte.MaxValue, gray, gray, gray, byte.MaxValue, byte.MaxValue }))
        {
            return false;
        }

        if (!session.DrawPage(content, null, Matrix3x2.Identity, target.Tile, false, true)
            || !bytes.SequenceEqual(ClearRows))
        {
            return false;
        }

        target.Dispose();
        return !session.DrawPage(content, null, Matrix3x2.Identity, target, false);
    });

    /// <summary>Invalid storage and resources owned by a different backend cannot be drawn.</summary>
    [Test]
    public void RejectsIncompatibleInputs() => Gen.Byte.Sample(static level =>
    {
        var skia = new SkiaRenderBackend();
        using var foreign = skia.CreatePictureDevice(new(0, 0, 1, 1));
        using var other = foreign.Finish();
        using var image = skia.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [level], 1);
        var backend = new ManagedRenderBackend();
        using var managed = backend.CreatePictureDevice(new(0, 0, 1, 1));
        using var picture = managed.Finish();
        using var session = new ManagedDrawingSession();
        using var output = new MemoryStream();
        var valid = new PdfTileTarget(new byte[sizeof(uint)], 1, 1, sizeof(uint));
        if (session.DrawImage(image, default) || session.DrawImage(image, valid)
            || session.DrawPage(other, null, Matrix3x2.Identity, valid, false)
            || session.WriteSvg(other, null, 1, 1, false, output) || session.WriteSvg(picture, other, 1, 1, false, output)
            || !session.WriteSvg(picture, picture, 1, 1, false, output) || output.Length == 0)
        {
            return false;
        }

        var tile = backend.ComposeTile(other, new(0, 0, 1, 1), -1, 1, 1);
        try
        {
            using var invalid = new ManagedRenderTarget(new byte[level], 0, 1, 0);
            return false;
        }
        catch (ArgumentException ex)
        {
            return ex.ParamName == "pixels" && ReferenceEquals(tile.Picture, other) && tile.Tile == new PdfRect(0, 0, 1, 1);
        }
    });
}
