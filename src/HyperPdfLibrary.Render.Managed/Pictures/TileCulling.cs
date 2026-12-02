// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Render.Managed.Pictures;

/// <summary>Rejects drawing steps whose conservative coverage bounds miss a tile.</summary>
internal static class TileCulling
{
    /// <summary>The extra reach for coverage rounding and glyph placement.</summary>
    private const float PixelMargin = 2F;

    /// <summary>The extra reach for LCD text before the colour stripes are combined.</summary>
    private const float LcdMargin = 3F;

    /// <summary>The radius multiplier that contains every square cap.</summary>
    private const float CapReach = 2F;

    /// <summary>The coordinate limit above which intermediate float products may lose pixel precision.</summary>
    private const float PreciseLimit = 1 << 20;

    /// <summary>Checks whether the target covers only part of the recording.</summary>
    /// <param name="bounds">The recording's bounds.</param>
    /// <param name="matrix">The recording transform.</param>
    /// <param name="clip">The device clip.</param>
    /// <returns>Whether the replay can benefit from culling.</returns>
    internal static bool IsPartial(PdfRect bounds, Matrix3x2 matrix, PixelRect clip)
    {
        var box = Transform(bounds, matrix);
        return !bounds.IsEmpty && (box.Left < clip.Left || box.Top < clip.Top || box.Right > clip.Right || box.Bottom > clip.Bottom);
    }

    /// <summary>Checks whether a step can be skipped without affecting pixels or later steps.</summary>
    /// <param name="canvas">The canvas being drawn into.</param>
    /// <param name="op">The drawing step.</param>
    /// <param name="matrix">The step's transform.</param>
    /// <returns>Whether it misses the active clip.</returns>
    internal static bool MissesClip(RasterCanvas canvas, in PictureOp op, Matrix3x2 matrix)
    {
        if (canvas.IsInLayer || op.Picture is not null)
        {
            return false;
        }

        var margin = PixelMargin;
        PdfRect bounds;
        switch (op.Kind)
        {
            case PictureOpKind.Fill when op.Path is { } path:
                {
                    bounds = path.Bounds;
                    if (op.IsText)
                    {
                        matrix = canvas.Style.Place(matrix);
                        margin = canvas.Style.Lcd ? LcdMargin : PixelMargin;
                    }

                    break;
                }

            case PictureOpKind.Stroke when op.Path is { } path:
                {
                    var width = canvas.Style.FitStroke(path, op.Stroke.Width, ref matrix, op.Flag);
                    var scale = MathF.Sqrt(MathF.Abs(matrix.GetDeterminant()));
                    var reach = Stroker.HalfWidth(width, scale) * MathF.Max(op.Stroke.MiterLimit, CapReach);
                    bounds = path.Bounds.Inflate(reach, reach);
                    break;
                }

            case PictureOpKind.Image:
                {
                    bounds = new(0, 0, 1, 1);
                    break;
                }

            default:
                {
                    return false;
                }
        }

        return Outside(bounds, matrix, canvas.ClipBounds, margin);
    }

    /// <summary>Tests a transformed box with room for raster coverage.</summary>
    /// <param name="bounds">The box in path or image units.</param>
    /// <param name="matrix">The device transform.</param>
    /// <param name="clip">The active device clip.</param>
    /// <param name="margin">The coverage allowance in pixels.</param>
    /// <returns>Whether the transformed box stays outside the clip.</returns>
    private static bool Outside(PdfRect bounds, Matrix3x2 matrix, PixelRect clip, float margin)
    {
        // Large opposing terms can cancel in a transform. Do not guess its coverage at subpixel precision.
        var horizontal = MathF.Max(MathF.Abs(bounds.Left), MathF.Abs(bounds.Right));
        var vertical = MathF.Max(MathF.Abs(bounds.Top), MathF.Abs(bounds.Bottom));
        var limit = (horizontal * (MathF.Abs(matrix.M11) + MathF.Abs(matrix.M12)))
            + (vertical * (MathF.Abs(matrix.M21) + MathF.Abs(matrix.M22))) + MathF.Abs(matrix.M31) + MathF.Abs(matrix.M32);
        if (!(limit < PreciseLimit))
        {
            return false;
        }

        var box = Transform(bounds, matrix);
        return box.Right + margin < clip.Left || box.Bottom + margin < clip.Top
            || box.Left - margin > clip.Right || box.Top - margin > clip.Bottom;
    }

    /// <summary>Transforms the four corners and takes their enclosing device box.</summary>
    /// <param name="bounds">The source box.</param>
    /// <param name="matrix">The transform.</param>
    /// <returns>The box enclosing the transformed corners.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PdfRect Transform(PdfRect bounds, Matrix3x2 matrix)
    {
        var first = Vector2.Transform(new(bounds.Left, bounds.Top), matrix);
        var second = Vector2.Transform(new(bounds.Right, bounds.Top), matrix);
        var third = Vector2.Transform(new(bounds.Left, bounds.Bottom), matrix);
        var fourth = Vector2.Transform(new(bounds.Right, bounds.Bottom), matrix);
        var low = Vector2.Min(Vector2.Min(first, second), Vector2.Min(third, fourth));
        var high = Vector2.Max(Vector2.Max(first, second), Vector2.Max(third, fourth));
        return new(low.X, low.Y, high.X, high.Y);
    }
}
