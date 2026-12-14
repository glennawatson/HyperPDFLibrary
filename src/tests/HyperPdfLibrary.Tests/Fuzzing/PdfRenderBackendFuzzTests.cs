// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Xml;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that replaying a recording onto a tile honours geometry, row padding and the requested background.</summary>
public sealed class PdfRenderBackendFuzzTests
{
    /// <summary>The largest tile side used for a recorded rectangle.</summary>
    private const int MaxSide = 32;

    /// <summary>The smallest tile that leaves a border around a painted rectangle.</summary>
    private const int MinSide = 4;

    /// <summary>The bytes in one tile pixel.</summary>
    private const int Channels = 4;

    /// <summary>Both backends leave the border alone and fill every interior pixel with the specified colour.</summary>
    /// <param name="skia">Whether to use the Skia backend.</param>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public void ReplayPreservesInteriorAndBackground(bool skia)
    {
        IPdfRenderBackend backend = skia ? new SkiaRenderBackend() : new ManagedRenderBackend();
        Gen.Select(Gen.Int[MinSide, MaxSide], Gen.Byte, Gen.Bool, Gen.Bool).Sample((side, blue, transparent, gray) =>
        {
            var bounds = PdfRect.Create(0, 0, side, side);
            var path = new PdfPathBuilder();
            path.AddRect(new(1, 1, side - 1, side - 1));
            var outline = path.Detach();
            var state = new GraphicsState { Fill = ColorState.Black with { Rgb = blue } };
            var session = backend.GetDrawingSession();
            using var recorder = backend.CreatePictureDevice(bounds, new(PdfRenderQuality.Default, Matrix3x2.Identity));
            recorder.Save();
            recorder.BeginMarkedContent("Span"u8, null);
            recorder.Clip(outline, gray, Matrix3x2.Identity);
            recorder.Fill(outline, !gray, ref state);
            recorder.EndMarkedContent();
            recorder.Restore();
            using var picture = recorder.Finish();
            using var emptyDevice = backend.CreatePictureDevice(bounds);
            using var empty = emptyDevice.Finish();
            var stride = (side + 1) * Channels;
            var pixels = new byte[side * stride];
            var tile = new PdfTileTarget(pixels, side, side, stride);
            var interior = stride + Channels;
            var annotations = gray ? empty : null;
            var drawn = transparent
                ? session.DrawPage(picture, annotations, Matrix3x2.Identity, tile, gray, true)
                : session.DrawPage(picture, annotations, Matrix3x2.Identity, tile, gray);
            return drawn && picture.ApproximateBytesUsed > 0 && ReferenceEquals(session, backend.GetDrawingSession())
                && backend.RecordsForDevice == skia && pixels[Channels - 1] == (transparent ? 0 : byte.MaxValue)
                && pixels[interior + Channels - 1] == byte.MaxValue && pixels[stride - 1] == 0
                && (gray ? pixels[interior] == pixels[interior + 1] : pixels[interior] == blue)
                && !session.DrawPage(picture, annotations, Matrix3x2.Identity, default(PdfTileTarget), gray);
        });
    }

    /// <summary>SVG export of a recorded shape writes an SVG document, with or without a second recording.</summary>
    /// <param name="skia">Whether to use the Skia backend.</param>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public void ExportWritesAnSvgDocument(bool skia)
    {
        IPdfRenderBackend backend = skia ? new SkiaRenderBackend() : new ManagedRenderBackend();
        Gen.Select(Gen.Int[MinSide, MaxSide], Gen.Bool).Sample((side, background) =>
        {
            var bounds = PdfRect.Create(0, 0, side, side);
            var builder = new PdfPathBuilder();
            builder.MoveTo(0, 0);
            builder.LineTo(side, 1);
            builder.QuadTo(0, side, 1, 1);
            builder.CubicTo(1, 0, 0, 1, side, side);
            builder.Close();
            using var recorder = backend.CreatePictureDevice(bounds);
            var state = new GraphicsState();
            recorder.Stroke(builder.Detach(), ref state);
            using var picture = recorder.Finish();
            var session = backend.GetDrawingSession();
            using var budget = FuzzInputs.Budget();
            using var stream = new MemoryStream();
            var wrote = background ? session.WriteSvg(picture, null, side, side, true, stream, budget.Token) : session.WriteSvg(picture, picture, side, side, false, stream);
            stream.Position = 0;
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            return wrote && reader.MoveToContent() == XmlNodeType.Element && reader.LocalName == "svg" && reader.Read();
        });
    }
}
