// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Render.Managed.Svg;

/// <summary>Writes paths as SVG vectors or uses a CPU preview for pages with effects that SVG cannot draw the same way.</summary>
internal static class ManagedSvgWriter
{
    /// <summary>The SVG namespace.</summary>
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>The SVG width attribute.</summary>
    private const string WidthAttribute = "width";

    /// <summary>The SVG height attribute.</summary>
    private const string HeightAttribute = "height";

    /// <summary>The longest side of a raster preview, in pixels.</summary>
    private const int MaxPreviewSide = 3072;

    /// <summary>The preview pixels per point on a page that fits.</summary>
    private const float PreviewScale = 2F;

    /// <summary>The bit where the alpha channel starts.</summary>
    private const int AlphaShift = 24;

    /// <summary>The bit where the red channel starts.</summary>
    private const int RedShift = 16;

    /// <summary>The bit where the green channel starts.</summary>
    private const int GreenShift = 8;

    /// <summary>Writes the page and optional annotations.</summary>
    /// <param name="page">The page recording.</param>
    /// <param name="annotations">The annotation recording.</param>
    /// <param name="width">The page width in points.</param>
    /// <param name="height">The page height in points.</param>
    /// <param name="background">Whether to put white behind the drawing.</param>
    /// <param name="output">The stream to write to.</param>
    /// <param name="cancellationToken">Cancels export.</param>
    /// <returns>Whether the page dimensions were valid and SVG was written.</returns>
    internal static bool Write(ManagedPicture page, ManagedPicture? annotations, float width, float height, bool background, Stream output, CancellationToken cancellationToken)
    {
        if (width <= 0 || height <= 0 || !float.IsFinite(width) || !float.IsFinite(height))
        {
            return false;
        }

        var vectors = SupportsVectors(page, cancellationToken) && (annotations is null || SupportsVectors(annotations, cancellationToken));
        using var writer = XmlWriter.Create(output, new XmlWriterSettings { OmitXmlDeclaration = true, Encoding = new UTF8Encoding(false) });
        writer.WriteStartElement("svg", SvgNamespace);
        writer.WriteAttributeString(WidthAttribute, XmlConvert.ToString(width));
        writer.WriteAttributeString(HeightAttribute, XmlConvert.ToString(height));
        writer.WriteAttributeString("viewBox", string.Create(CultureInfo.InvariantCulture, $"0 0 {width} {height}"));
        if (background)
        {
            writer.WriteStartElement("rect", SvgNamespace);
            writer.WriteAttributeString(WidthAttribute, "100%");
            writer.WriteAttributeString(HeightAttribute, "100%");
            writer.WriteAttributeString("fill", "white");
            writer.WriteEndElement();
        }

        if (vectors)
        {
            var clipId = 0;
            WritePicture(writer, page, Matrix3x2.Identity, ref clipId, cancellationToken);
            if (annotations is not null)
            {
                WritePicture(writer, annotations, Matrix3x2.Identity, ref clipId, cancellationToken);
            }
        }
        else
        {
            WritePreview(writer, page, annotations, width, height, background, cancellationToken);
        }

        writer.WriteEndElement();
        return true;
    }

    /// <summary>Checks whether the picture can be expressed as SVG paths without losing drawing operations.</summary>
    /// <param name="picture">The recording.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Whether every operation has a vector form.</returns>
    private static bool SupportsVectors(ManagedPicture picture, CancellationToken cancellationToken)
    {
        foreach (ref readonly var op in picture.Operations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (op.Kind == PictureOpKind.Picture && op.Picture is { } nested)
            {
                if (!SupportsVectors(nested, cancellationToken))
                {
                    return false;
                }

                continue;
            }

            if (op.Kind is < PictureOpKind.Save or > PictureOpKind.Stroke || op.Blend != PdfBlendMode.Normal || op.Shader is not null || op.Picture is not null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes the recorded paths and their nested clips.</summary>
    /// <param name="svg">The SVG writer.</param>
    /// <param name="picture">The recording.</param>
    /// <param name="transform">The transform from the recording into the page.</param>
    /// <param name="clipId">The last clip identifier used.</param>
    /// <param name="cancellationToken">Cancels writing the drawing steps.</param>
    private static void WritePicture(XmlWriter svg, ManagedPicture picture, Matrix3x2 transform, ref int clipId, CancellationToken cancellationToken)
    {
        var clips = 0;
        var saved = new Stack<int>();
        foreach (ref readonly var op in picture.Operations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var matrix = op.Matrix * transform;
            if (op.Picture is { } nested)
            {
                WritePicture(svg, nested, matrix, ref clipId, cancellationToken);
                continue;
            }

            switch (op.Kind)
            {
                case PictureOpKind.Save:
                    {
                        saved.Push(clips);
                        break;
                    }

                case PictureOpKind.Restore:
                    {
                        if (saved.TryPop(out var previous))
                        {
                            CloseClips(svg, ref clips, previous);
                        }

                        break;
                    }

                case PictureOpKind.Clip:
                    {
                        WriteClip(svg, op, matrix, ref clipId, ref clips);
                        break;
                    }

                default:
                    {
                        // SupportsVectors admits only filled and stroked paths after clips, state changes and nested pictures.
                        if (op.Path is { } shape)
                        {
                            WritePath(svg, shape, matrix);
                            WritePaint(svg, op);
                            svg.WriteEndElement();
                        }

                        break;
                    }
            }
        }

        CloseClips(svg, ref clips, 0);
    }

    /// <summary>Opens a clipping group for a recorded path.</summary>
    /// <param name="svg">The SVG writer.</param>
    /// <param name="op">The recorded clip.</param>
    /// <param name="matrix">The transform into page coordinates.</param>
    /// <param name="clipId">The last assigned clip identifier.</param>
    /// <param name="clips">The number of open clipping groups.</param>
    private static void WriteClip(XmlWriter svg, in PictureOp op, Matrix3x2 matrix, ref int clipId, ref int clips)
    {
        if (op.Path is not { } path)
        {
            return;
        }

        clipId++;
        var name = string.Create(CultureInfo.InvariantCulture, $"clip{clipId}");
        svg.WriteStartElement("clipPath", SvgNamespace);
        svg.WriteAttributeString("id", name);
        WritePath(svg, path, matrix);
        svg.WriteAttributeString("clip-rule", op.Flag ? "evenodd" : "nonzero");
        svg.WriteEndElement();
        svg.WriteEndElement();
        svg.WriteStartElement("g", SvgNamespace);
        svg.WriteAttributeString("clip-path", $"url(#{name})");
        clips++;
    }

    /// <summary>Ends clipping groups back to the saved depth.</summary>
    /// <param name="svg">The SVG writer.</param>
    /// <param name="clips">The current clip depth.</param>
    /// <param name="depth">The depth to restore.</param>
    private static void CloseClips(XmlWriter svg, ref int clips, int depth)
    {
        while (clips > depth)
        {
            svg.WriteEndElement();
            clips--;
        }
    }

    /// <summary>Starts a path element with its geometry and transform.</summary>
    /// <param name="svg">The SVG writer.</param>
    /// <param name="shape">The path.</param>
    /// <param name="matrix">The transform from the path into the page.</param>
    private static void WritePath(XmlWriter svg, PdfPath shape, Matrix3x2 matrix)
    {
        var data = new StringBuilder();
        foreach (ref readonly var command in shape.Commands)
        {
            var point = command.Point;
            var first = command.Control1;
            var second = command.Control2;
            _ = command.Kind switch
            {
                PdfPathCommandKind.MoveTo => data.Append(CultureInfo.InvariantCulture, $"M{point.X} {point.Y}"),
                PdfPathCommandKind.LineTo => data.Append(CultureInfo.InvariantCulture, $"L{point.X} {point.Y}"),
                PdfPathCommandKind.QuadraticTo => data.Append(CultureInfo.InvariantCulture, $"Q{first.X} {first.Y} {point.X} {point.Y}"),
                PdfPathCommandKind.CubicTo => data.Append(CultureInfo.InvariantCulture, $"C{first.X} {first.Y} {second.X} {second.Y} {point.X} {point.Y}"),
                _ => data.Append('Z'),
            };
        }

        svg.WriteStartElement("path", SvgNamespace);
        svg.WriteAttributeString("d", data.ToString());
        if (!matrix.IsIdentity)
        {
            svg.WriteAttributeString("transform", string.Create(CultureInfo.InvariantCulture, $"matrix({matrix.M11} {matrix.M12} {matrix.M21} {matrix.M22} {matrix.M31} {matrix.M32})"));
        }
    }

    /// <summary>Writes the path's colour, opacity and stroke or fill attributes.</summary>
    /// <param name="svg">The SVG writer.</param>
    /// <param name="op">The paint step.</param>
    private static void WritePaint(XmlWriter svg, in PictureOp op)
    {
        var alpha = (byte)(op.Color >> AlphaShift);
        var red = Straight((byte)(op.Color >> RedShift), alpha);
        var green = Straight((byte)(op.Color >> GreenShift), alpha);
        var blue = Straight((byte)op.Color, alpha);
        var stroke = op.Kind == PictureOpKind.Stroke;
        svg.WriteAttributeString(stroke ? "stroke" : "fill", string.Create(CultureInfo.InvariantCulture, $"#{red:x2}{green:x2}{blue:x2}"));
        if (alpha != byte.MaxValue)
        {
            svg.WriteAttributeString("opacity", XmlConvert.ToString((float)alpha / byte.MaxValue));
        }

        if (stroke)
        {
            WriteStroke(svg, op.Stroke);
        }
        else if (op.Flag)
        {
            svg.WriteAttributeString("fill-rule", "evenodd");
        }
    }

    /// <summary>Writes the stroke geometry and dash pattern.</summary>
    /// <param name="svg">The SVG writer.</param>
    /// <param name="stroke">The stroke style.</param>
    private static void WriteStroke(XmlWriter svg, in StrokeStyle stroke)
    {
        const int squared = 2;
        svg.WriteAttributeString("fill", "none");
        if (stroke.Width <= 0)
        {
            svg.WriteAttributeString("vector-effect", "non-scaling-stroke");
        }
        else
        {
            svg.WriteAttributeString("stroke-width", XmlConvert.ToString(stroke.Width));
        }

        svg.WriteAttributeString("stroke-linecap", stroke.Cap switch { 1 => "round", squared => "square", _ => "butt" });
        svg.WriteAttributeString("stroke-linejoin", stroke.Join switch { 1 => "round", squared => "bevel", _ => "miter" });
        svg.WriteAttributeString("stroke-miterlimit", XmlConvert.ToString(Math.Max(1, stroke.MiterLimit)));
        if (stroke.Dash.IsEmpty)
        {
            return;
        }

        var pattern = new StringBuilder();
        foreach (var dash in stroke.Dash.Span)
        {
            _ = pattern.Append(CultureInfo.InvariantCulture, $"{dash} ");
        }

        svg.WriteAttributeString("stroke-dasharray", pattern.ToString());
        svg.WriteAttributeString("stroke-dashoffset", XmlConvert.ToString(stroke.DashPhase));
    }

    /// <summary>Converts a premultiplied channel to straight alpha.</summary>
    /// <param name="channel">The premultiplied channel.</param>
    /// <param name="alpha">The opacity.</param>
    /// <returns>The straight channel.</returns>
    private static int Straight(byte channel, byte alpha) => alpha == 0 ? 0 : (channel * byte.MaxValue) / alpha;

    /// <summary>Embeds a bounded CPU raster of drawings that need the PDF compositor.</summary>
    /// <param name="svg">The SVG writer.</param>
    /// <param name="page">The page recording.</param>
    /// <param name="annotations">The annotation recording.</param>
    /// <param name="width">The page width in points.</param>
    /// <param name="height">The page height in points.</param>
    /// <param name="background">Whether to put white behind the drawing.</param>
    /// <param name="cancellationToken">Cancels preparing and encoding the preview.</param>
    private static void WritePreview(XmlWriter svg, ManagedPicture page, ManagedPicture? annotations, float width, float height, bool background, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var scale = Math.Min(PreviewScale, MaxPreviewSide / Math.Max(width, height));
        var pixelsAcross = Math.Max(1, (int)MathF.Ceiling(width * scale));
        var pixelsDown = Math.Max(1, (int)MathF.Ceiling(height * scale));
        var transform = Matrix3x2.CreateScale(pixelsAcross / width, pixelsDown / height);
        using var layer = new RasterLayer();
        using var canvas = new RasterCanvas();
        layer.Resize(pixelsAcross, pixelsDown);
        layer.Fill(background ? uint.MaxValue : 0);
        canvas.Begin(layer);
        page.Draw(canvas, transform);
        annotations?.Draw(canvas, transform);
        var png = PdfRasterFiles.EncodePremultipliedBgra(MemoryMarshal.AsBytes(layer.OwnedPixels), pixelsAcross, pixelsDown, pixelsAcross * RasterLayer.BytesPerPixel, cancellationToken);
        svg.WriteStartElement("image", SvgNamespace);
        svg.WriteAttributeString(WidthAttribute, "100%");
        svg.WriteAttributeString(HeightAttribute, "100%");
        svg.WriteAttributeString("preserveAspectRatio", "none");
        svg.WriteStartAttribute("href");
        svg.WriteString("data:image/png;base64,");
        svg.WriteBase64(png, 0, png.Length);
        svg.WriteEndAttribute();
        svg.WriteEndElement();
    }
}
