// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Writes an SVG scene as a form XObject, once per document, so every place the picture is drawn shares the same vector
/// content and resources.
/// </summary>
internal static class SvgRenderer
{
    /// <summary>The index of a radial gradient's focus x, and of a linear gradient's y2.</summary>
    private const int FocusX = 3;

    /// <summary>The index of a radial gradient's focus y.</summary>
    private const int FocusY = 4;

    /// <summary>The smallest side a bounding box is taken to have, so a flat shape still maps a gradient.</summary>
    private const float SmallestSide = 1e-3F;

    /// <summary>Writes a scene as a form.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="scene">The scene.</param>
    /// <returns>The form's object, whose box is the picture's size in points.</returns>
    internal static PdfObjectId WriteForm(PdfDocumentCreator creator, SvgScene scene)
    {
        var id = creator.Builder.Reserve();
        var form = creator.BeginForm(id, scene.Width, scene.Height);
        try
        {
            ref var content = ref form.Content;

            // SVG's y goes down from the top; the form's goes up from the bottom.
            content.Transform(1F, 0F, 0F, -1F, 0F, scene.Height);
            if (scene.ViewClip)
            {
                content.Rectangle(0F, 0F, scene.Width, scene.Height);
                content.Clip();
                content.EndPath();
            }

            Concat(ref content, scene.ViewTransform);
            var fonts = new Dictionary<FontKey, PdfCanvasFont>();
            foreach (var item in scene.Items)
            {
                DrawItem(ref form, creator, item, fonts);
            }

            form.FinishAsForm();
        }
        finally
        {
            form.Dispose();
        }

        return id;
    }

    /// <summary>Adds a matrix to the current transform.</summary>
    /// <param name="content">The content.</param>
    /// <param name="m">The matrix.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Concat(ref PdfContentBuilder content, Matrix3x2 m) => content.Transform(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);

    /// <summary>Draws one item inside its clips.</summary>
    /// <param name="form">The form.</param>
    /// <param name="creator">The document.</param>
    /// <param name="item">The item.</param>
    /// <param name="fonts">The fonts used so far.</param>
    private static void DrawItem(ref PdfPageCanvas form, PdfDocumentCreator creator, SvgItem item, Dictionary<FontKey, PdfCanvasFont> fonts)
    {
        ref var content = ref form.Content;
        content.SaveState();
        foreach (var clip in item.Clips)
        {
            WritePath(ref content, clip.Segments);
            if (clip.EvenOdd)
            {
                content.ClipEvenOdd();
            }
            else
            {
                content.Clip();
            }

            content.EndPath();
        }

        Concat(ref content, item.Transform);
        if (item is SvgShape shape)
        {
            DrawShape(ref form, creator, shape);
        }
        else if (item is SvgText text)
        {
            DrawText(ref form, creator, text, fonts);
        }

        content.RestoreState();
    }

    /// <summary>Fills and strokes a shape.</summary>
    /// <param name="form">The form.</param>
    /// <param name="creator">The document.</param>
    /// <param name="shape">The shape.</param>
    private static void DrawShape(ref PdfPageCanvas form, PdfDocumentCreator creator, SvgShape shape)
    {
        if (shape.Fill.Kind != SvgPaintKind.None && shape.FillOpacity > 0F)
        {
            Fill(ref form, creator, shape);
        }

        if (shape.StrokePaint.Kind != SvgPaintKind.None && shape.StrokeOpacity > 0F && shape.Stroke.Width > 0F)
        {
            Stroke(ref form, creator, shape);
        }
    }

    /// <summary>Fills a shape with a colour or a gradient.</summary>
    /// <param name="form">The form.</param>
    /// <param name="creator">The document.</param>
    /// <param name="shape">The shape.</param>
    private static void Fill(ref PdfPageCanvas form, PdfDocumentCreator creator, SvgShape shape)
    {
        ref var content = ref form.Content;
        content.SaveState();
        SetOpacity(ref form, creator, shape.FillOpacity);
        WritePath(ref content, shape.Segments);
        if (shape.Fill.Gradient is { } gradient)
        {
            if (shape.EvenOdd)
            {
                content.ClipEvenOdd();
            }
            else
            {
                content.Clip();
            }

            content.EndPath();
            PaintGradient(ref form, creator, gradient, shape.Segments);
        }
        else
        {
            var color = shape.Fill.Color;
            content.SetFillRgb(color.X, color.Y, color.Z);
            if (shape.EvenOdd)
            {
                content.FillEvenOdd();
            }
            else
            {
                content.Fill();
            }
        }

        content.RestoreState();
    }

    /// <summary>Strokes a shape's outline; a gradient stroke is drawn in its first stop's colour.</summary>
    /// <param name="form">The form.</param>
    /// <param name="creator">The document.</param>
    /// <param name="shape">The shape.</param>
    private static void Stroke(ref PdfPageCanvas form, PdfDocumentCreator creator, SvgShape shape)
    {
        ref var content = ref form.Content;
        content.SaveState();
        SetOpacity(ref form, creator, shape.StrokeOpacity);
        var color = shape.StrokePaint.Gradient is { } gradient ? gradient.Stops[0].Color : shape.StrokePaint.Color;
        var stroke = shape.Stroke;
        content.SetStrokeRgb(color.X, color.Y, color.Z);
        content.SetLineWidth(stroke.Width);
        content.SetLineCap(stroke.Cap);
        content.SetLineJoin(stroke.Join);
        content.SetMiterLimit(stroke.MiterLimit);
        if (stroke.Dashes.Length > 0)
        {
            content.SetDash(stroke.Dashes, stroke.DashOffset);
        }

        WritePath(ref content, shape.Segments);
        content.Stroke();
        content.RestoreState();
    }

    /// <summary>Sets the opacity of what is painted next, when it is less than one.</summary>
    /// <param name="form">The form.</param>
    /// <param name="creator">The document.</param>
    /// <param name="opacity">The opacity.</param>
    private static void SetOpacity(ref PdfPageCanvas form, PdfDocumentCreator creator, float opacity)
    {
        if (opacity >= 1F)
        {
            return;
        }

        form.Content.SetGraphicsState(form.Resources.AddGraphicsState(creator.GetOpacityState(opacity)).Utf8);
    }

    /// <summary>Paints a gradient over the current clip, in the gradient's own space.</summary>
    /// <param name="form">The form.</param>
    /// <param name="creator">The document.</param>
    /// <param name="gradient">The gradient.</param>
    /// <param name="segments">The shape, whose bounding box bounding box units are fractions of.</param>
    private static void PaintGradient(ref PdfPageCanvas form, PdfDocumentCreator creator, SvgGradient gradient, List<SvgSegment> segments)
    {
        var space = gradient.Transform;
        if (gradient.BoundingBoxUnits)
        {
            GetBounds(segments, out var low, out var high);
            var size = Vector2.Max(high - low, new(SmallestSide));
            space *= new Matrix3x2(size.X, 0F, 0F, size.Y, low.X, low.Y);
        }

        Concat(ref form.Content, space);
        var stops = new PdfGradientStop[gradient.Stops.Count];
        for (var i = 0; i < stops.Length; i++)
        {
            var stop = gradient.Stops[i];
            stops[i] = new(stop.Offset, stop.Color.X, stop.Color.Y, stop.Color.Z);
        }

        var c = gradient.Coordinates;
        var shading = gradient.Radial
            ? PdfShadingWriter.AddRadial(creator.Sink, new(c[FocusX], c[FocusY], 0F), new(c[0], c[1], c[2]), stops, true, true)
            : PdfShadingWriter.AddAxial(creator.Sink, new(c[0], c[1]), new(c[2], c[FocusX]), stops, true, true);
        form.Content.PaintShading(form.Resources.AddShading(shading).Utf8);
    }

    /// <summary>Finds the bounding box of a path, counting its control points.</summary>
    /// <param name="segments">The path.</param>
    /// <param name="low">The smallest x and y.</param>
    /// <param name="high">The largest x and y.</param>
    private static void GetBounds(List<SvgSegment> segments, out Vector2 low, out Vector2 high)
    {
        low = new(float.MaxValue);
        high = new(float.MinValue);
        foreach (var segment in segments)
        {
            low = Vector2.Min(low, segment.End);
            high = Vector2.Max(high, segment.End);
            if (segment.Kind != SvgSegmentKind.Cubic)
            {
                continue;
            }

            low = Vector2.Min(low, Vector2.Min(segment.Control1, segment.Control2));
            high = Vector2.Max(high, Vector2.Max(segment.Control1, segment.Control2));
        }
    }

    /// <summary>Draws a line of text, flipped back upright so it reads in SVG's y-down space.</summary>
    /// <param name="form">The form.</param>
    /// <param name="creator">The document.</param>
    /// <param name="text">The text.</param>
    /// <param name="fonts">The fonts used so far.</param>
    private static void DrawText(ref PdfPageCanvas form, PdfDocumentCreator creator, SvgText text, Dictionary<FontKey, PdfCanvasFont> fonts)
    {
        ref var font = ref CollectionsMarshal.GetValueRefOrAddDefault(fonts, new(text.Family, text.Bold, text.Italic), out _);
        font ??= PdfFontFamily.FromBundled(creator, text.Family).Select(text.Bold, text.Italic);

        var x = text.Position.X - (text.Anchor * font.Measure(text.Text, text.Size));
        ref var content = ref form.Content;
        SetOpacity(ref form, creator, text.FillOpacity);
        content.SetFillRgb(text.Color.X, text.Color.Y, text.Color.Z);
        content.Transform(1F, 0F, 0F, -1F, x, text.Position.Y);
        form.DrawUnmarkedText(font, text.Size, 0F, 0F, text.Text);
    }

    /// <summary>Writes one segment of a path.</summary>
    /// <param name="content">The content.</param>
    /// <param name="segment">The segment.</param>
    private static void WriteSegment(ref PdfContentBuilder content, in SvgSegment segment)
    {
        if (segment.Kind == SvgSegmentKind.Move)
        {
            content.MoveTo(segment.End.X, segment.End.Y);
        }
        else if (segment.Kind == SvgSegmentKind.Line)
        {
            content.LineTo(segment.End.X, segment.End.Y);
        }
        else if (segment.Kind == SvgSegmentKind.Cubic)
        {
            content.CurveTo(segment.Control1.X, segment.Control1.Y, segment.Control2.X, segment.Control2.Y, segment.End.X, segment.End.Y);
        }
        else
        {
            content.ClosePath();
        }
    }

    /// <summary>Writes a path.</summary>
    /// <param name="content">The content.</param>
    /// <param name="segments">The path.</param>
    private static void WritePath(ref PdfContentBuilder content, List<SvgSegment> segments)
    {
        foreach (var segment in segments)
        {
            WriteSegment(ref content, segment);
        }
    }

    /// <summary>A bundled typeface and style, for finding the font made for it.</summary>
    /// <param name="Family">The typeface.</param>
    /// <param name="Bold">Whether it is bold.</param>
    /// <param name="Italic">Whether it is italic.</param>
    private readonly record struct FontKey(Fonts.Embedding.PdfBundledFontFamily Family, bool Bold, bool Italic);
}
