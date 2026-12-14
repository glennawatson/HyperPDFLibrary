// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Xml;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Render.Managed.Svg;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Reads back vector geometry, clipping, strokes and embedded raster previews from the managed SVG exporter.</summary>
public sealed class ManagedSvgWriterFuzzTests
{
    /// <summary>Saved clips enclose nested paths and retain distinct identifiers across annotation and page drawings.</summary>
    /// <param name="cancellationToken">Cancels SVG export.</param>
    [Test]
    public void NestedClipsKeepGeometryAndStrokeStyles(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample((seed, evenOdd, annotations) =>
    {
        var shape = MakeShape();
        var identity = Matrix3x2.Identity;
        var cap = seed % 0x03;
        var line = new PictureOp(PictureOpKind.Stroke, identity)
        {
            Path = shape, Color = evenOdd ? 0 : (uint)seed << 0x18, Stroke = new(evenOdd ? 0 : 1, cap, cap, seed, evenOdd ? new float[] { 1, 1 } : default, seed),
        };
        using var nested = new ManagedPicture([line], default);
        using var picture = new ManagedPicture(
            [
                new(PictureOpKind.Clip, identity), new(PictureOpKind.Fill, identity), new(PictureOpKind.Stroke, identity),
                new(PictureOpKind.Restore, identity), new(PictureOpKind.Save, identity), new(PictureOpKind.Clip, identity) { Path = shape, Flag = evenOdd },
                new(PictureOpKind.Fill, identity) { Path = shape, Color = uint.MaxValue, Flag = evenOdd },
                new(PictureOpKind.Picture, Matrix3x2.CreateTranslation(1, 1)) { Picture = nested }, new(PictureOpKind.Restore, identity),
            ],
            default);
        using var stream = new MemoryStream();
        if (!ManagedSvgWriter.Write(picture, annotations ? picture : null, seed + 1, 1, evenOdd, stream, cancellationToken))
        {
            return false;
        }

        stream.Position = 0;
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var paths = 0;
        var clips = 0;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.LocalName == "clipPath")
            {
                clips++;
                if (reader.GetAttribute("id") != string.Create(CultureInfo.InvariantCulture, $"clip{clips}"))
                {
                    return false;
                }
            }

            if (reader.LocalName != "path")
            {
                continue;
            }

            paths++;
            if (reader.GetAttribute("d") != "M0 0L1 1Q1 0 1 1C0 1 0 0 1 0Z" || (reader.GetAttribute("stroke") is not null
                && (reader.GetAttribute("stroke-linecap") != (cap switch { 0 => "butt", 1 => "round", _ => "square" })
                    || reader.GetAttribute("stroke-linejoin") != (cap switch { 0 => "miter", 1 => "round", _ => "bevel" })
                    || reader.GetAttribute("transform") != "matrix(1 0 0 1 1 1)" || (reader.GetAttribute("stroke-dasharray") is not null) != evenOdd
                    || (evenOdd && reader.GetAttribute("opacity") != "0"))))
            {
                return false;
            }
        }

        return clips == (annotations ? sizeof(ushort) : 1) && paths == clips * 0x03;
    });

    /// <summary>Unsupported vector paint is exported as a decodable PNG with the device dimensions of the preview.</summary>
    /// <param name="cancellationToken">Cancels SVG export.</param>
    [Test]
    public void UnsupportedPaintUsesSizedPreview(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample((seed, background, annotate) =>
    {
        using var gradient = (ManagedRenderShader)new ManagedRenderBackend().CreateLinearGradient(default, new(1, 0), [PdfColor.White], [], PdfShaderTileMode.Clamp);
        using var clear = new ManagedPicture([], default);
        PictureOp operation = (seed % 0x06) switch
        {
            0 => new(PictureOpKind.Picture, Matrix3x2.Identity),
            1 => new(PictureOpKind.Fill, Matrix3x2.Identity) { Shader = gradient },
            0x02 => new(PictureOpKind.Fill, Matrix3x2.Identity) { Blend = PdfBlendMode.Multiply },
            0x03 => new(PictureOpKind.Fill, Matrix3x2.Identity) { Picture = clear },
            0x04 => new((PictureOpKind)(-1 - seed), Matrix3x2.Identity) { Path = MakeShape() },
            _ => new(PictureOpKind.Paint, Matrix3x2.Identity) { Color = uint.MaxValue },
        };
        using var child = new ManagedPicture([operation], default);
        using var nested = new ManagedPicture([new(PictureOpKind.Picture, Matrix3x2.Identity) { Picture = child }], default);
        using var output = new MemoryStream();
        foreach (var invalid in new[] { 0F, -1F, float.NaN, float.PositiveInfinity })
        {
            if (ManagedSvgWriter.Write(clear, null, invalid, 1, false, output, cancellationToken) || ManagedSvgWriter.Write(clear, null, 1, invalid, false, output, cancellationToken))
            {
                return false;
            }
        }

        if (!ManagedSvgWriter.Write(annotate ? clear : nested, annotate ? nested : null, seed + 1, 1, background, output, cancellationToken))
        {
            return false;
        }

        output.Position = 0;
        using var reader = XmlReader.Create(output, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        const string prefix = "data:image/png;base64,";
        if (!reader.ReadToFollowing("image") || reader.GetAttribute("href") is not { } source || !source.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var bytes = Convert.FromBase64String(source[prefix.Length..]);
        return bytes.AsSpan(1, 0x03).SequenceEqual("PNG"u8) && BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(0x10)) == (seed + 1) * sizeof(ushort)
            && BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(0x14)) == sizeof(ushort);
    });

    /// <summary>Makes a closed shape containing each supported drawing command.</summary>
    /// <returns>The path to export.</returns>
    private static PdfPath MakeShape()
    {
        var builder = new PdfPathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(1, 1);
        builder.QuadTo(1, 0, 1, 1);
        builder.CubicTo(0, 1, 0, 0, 1, 0);
        builder.Close();
        return builder.Detach();
    }
}
