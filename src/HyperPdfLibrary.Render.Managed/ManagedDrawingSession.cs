// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed.Images;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Render.Managed.Raster;
using HyperPdfLibrary.Render.Managed.Svg;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Render.Managed;

/// <summary>Draws recorded pictures into tiles. One session belongs to one thread, and reuses its canvas from tile to tile.</summary>
[DebuggerDisplay("ManagedDrawingSession")]
internal sealed class ManagedDrawingSession : IPdfDrawingSession, IDisposable
{
    /// <summary>An opaque white pixel, the paper under a page.</summary>
    private const uint White = 0xFFFFFFFF;

    /// <summary>The alpha of an opaque pixel, in its place in the pixel.</summary>
    private const uint Opaque = 0xFF000000;

    /// <summary>The factor that copies a gray byte into the blue, green and red bytes of a pixel.</summary>
    private const uint GrayToColor = 0x00010101;

    /// <summary>The weight of red in a gray made from a colour, out of 256.</summary>
    private const uint RedWeight = 77;

    /// <summary>The weight of green in a gray made from a colour, out of 256.</summary>
    private const uint GreenWeight = 150;

    /// <summary>The weight of blue in a gray made from a colour, out of 256.</summary>
    private const uint BlueWeight = 29;

    /// <summary>The shift of the red byte of a pixel.</summary>
    private const int RedShift = 16;

    /// <summary>The bits of one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The mask of one byte.</summary>
    private const uint ByteMask = 0xFF;

    /// <summary>The canvas, reused for every tile.</summary>
    private readonly RasterCanvas _canvas = new();

    /// <summary>The layer that stands for the tile's pixels while a tile is drawn.</summary>
    private readonly RasterLayer _tile = new();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool DrawPage(IPdfRenderPicture content, IPdfRenderPicture? annotations, Matrix3x2 matrix, PdfTileTarget target, bool grayscale) =>
        DrawPage(content, annotations, matrix, target, grayscale, transparent: false);

    /// <inheritdoc/>
    public unsafe bool DrawPage(IPdfRenderPicture content, IPdfRenderPicture? annotations, Matrix3x2 matrix, PdfTileTarget target, bool grayscale, bool transparent)
    {
        if (!target.IsValid || content is not ManagedPicture page)
        {
            return false;
        }

        fixed (byte* pixels = target.Pixels)
        {
            _tile.Borrow(pixels, target.Width, target.Height, target.Stride);
            try
            {
                _tile.Fill(transparent ? 0U : White);
                _canvas.Begin(_tile);
                page.Draw(_canvas, matrix, cull: true);
                (annotations as ManagedPicture)?.Draw(_canvas, matrix, cull: true);
                if (grayscale)
                {
                    ToGray(_tile);
                }
            }
            finally
            {
                _tile.Release();
            }
        }

        return true;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool DrawPage(IPdfRenderPicture content, IPdfRenderPicture? annotations, Matrix3x2 matrix, IPdfRenderTarget target, bool grayscale) =>
        target is ManagedRenderTarget { IsValid: true } memory && DrawPage(content, annotations, matrix, memory.Tile, grayscale);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool WriteSvg(IPdfRenderPicture content, IPdfRenderPicture? annotations, float width, float height, bool background, Stream output) =>
        WriteSvg(content, annotations, width, height, background, output, CancellationToken.None);

    /// <inheritdoc/>
    public bool WriteSvg(IPdfRenderPicture content, IPdfRenderPicture? annotations, float width, float height, bool background, Stream output, CancellationToken cancellationToken)
    {
        if (content is not ManagedPicture page || annotations is not (null or ManagedPicture))
        {
            return false;
        }

        return ManagedSvgWriter.Write(page, annotations as ManagedPicture, width, height, background, output, cancellationToken);
    }

    /// <inheritdoc/>
    public unsafe bool DrawImage(IPdfRenderImage image, PdfTileTarget target)
    {
        if (!target.IsValid || image is not ManagedRenderImage managed)
        {
            return false;
        }

        fixed (byte* pixels = target.Pixels)
        {
            _tile.Borrow(pixels, target.Width, target.Height, target.Stride);
            try
            {
                _tile.Fill(White);
                _canvas.Begin(_tile);

                // The image fills the tile, with its first line at the top.
                _canvas.Style = new() { SmoothImages = true };
                var toTile = new Matrix3x2(target.Width, 0, 0, -target.Height, 0, target.Height);
                ImageDrawing.Draw(_canvas, managed, toTile, new(PictureOpKind.Image, toTile) { Alpha = 1F, Flag = true, Color = Opaque });
            }
            finally
            {
                _tile.Release();
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _canvas.Dispose();
        _tile.Dispose();
    }

    /// <summary>Turns every pixel of a layer into the gray of the same brightness.</summary>
    /// <param name="layer">The layer.</param>
    private static void ToGray(RasterLayer layer)
    {
        for (var y = 0; y < layer.Height; y++)
        {
            foreach (ref var pixel in layer.Row(y))
            {
                var gray = (((pixel >> RedShift) & ByteMask) * RedWeight) + (((pixel >> ByteBits) & ByteMask) * GreenWeight) + ((pixel & ByteMask) * BlueWeight);
                pixel = (pixel & Opaque) | ((gray >> ByteBits) * GrayToColor);
            }
        }
    }
}
