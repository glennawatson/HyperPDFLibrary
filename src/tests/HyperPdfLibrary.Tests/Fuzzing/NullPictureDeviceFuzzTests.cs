// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that nested pattern recordings retain neither page geometry nor image data.</summary>
public sealed class NullPictureDeviceFuzzTests
{
    /// <summary>Drawing on a child recording leaves the parent empty, even when masks and marked content are used.</summary>
    [Test]
    public void NestedPaintDoesNotChargeThePage() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (edge, mask, smooth) =>
        {
            const int shadingObject = 4;
            using var doc = StructureDocuments.Open(string.Empty, "<< /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 1] >>");
            var properties = StructureDocuments.Dictionary(doc, shadingObject);
            var shading = PdfShading.Parse(PdfValue.FromDictionary(properties), null)!;
            var bounds = new PdfRect(0, 0, edge + 1, edge + 1);
            var path = new PdfPathBuilder();
            path.AddRect(bounds);
            var rectangle = path.Detach();
            using var pixel = ManagedTestRegistration.CreateServices().Backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [edge], 1);
            var state = new GraphicsState();
            using var parent = new NullPictureDevice(bounds);
            using var child = parent.CreatePictureDevice(bounds);
            child.Save();
            child.BeginGroup(default);
            child.Clip(rectangle, mask, Matrix3x2.Identity);
            child.BeginMarkedContent("Span"u8, properties);
            child.DrawGlyph(default, ref state);
            child.Fill(rectangle, mask, ref state);
            child.Stroke(rectangle, ref state);
            child.DrawImage(pixel, mask, smooth, ref state);
            child.PaintShading(shading, ref state);
            child.EndMarkedContent();
            child.EndGroup(default);
            child.Restore();
            using var drawing = child.Finish();
            using var enclosing = parent.Finish();
            return !child.RetainsPaths && child.Weight.ToArray().Length == 0 && drawing.ApproximateBytesUsed == 0 && enclosing.ApproximateBytesUsed == 0;
        });
}
