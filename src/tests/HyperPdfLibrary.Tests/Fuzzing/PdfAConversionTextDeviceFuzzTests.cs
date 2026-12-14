// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that conversion's text-only device does not create font usage for images, shadings or nested pictures.</summary>
public sealed class PdfAConversionTextDeviceFuzzTests
{
    /// <summary>Painting and clipping do not record a glyph. A recorded picture has no retained storage.</summary>
    [Test]
    public void NonTextPaintDoesNotInventAFontUse() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (edge, mask) =>
        {
            using var doc = StructureDocuments.Open("/Shading << /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 1] >>");
            var shading = PdfShading.Parse(doc.Catalog.Get(KnownName.Shading), null)!;
            using var pixel = ManagedTestRegistration.CreateServices().Backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [edge], 1);
            var device = new PdfAConversionTextDevice();
            var bounds = new PdfRect(0, 0, edge + 1, edge + 1);
            var builder = new PdfPathBuilder();
            builder.AddRect(bounds);
            var path = builder.Detach();
            var state = new GraphicsState();
            device.Save();
            device.BeginMarkedContent("P"u8, null);
            device.BeginGroup(default);
            device.Clip(path, mask, Matrix3x2.Identity);
            device.Fill(path, mask, ref state);
            device.Stroke(path, ref state);
            device.DrawImage(pixel, mask, false, ref state);
            device.PaintShading(shading, ref state);
            device.EndGroup(default);
            device.EndMarkedContent();
            device.Restore();
            using var child = device.CreatePictureDevice(bounds);
            using var picture = child.Finish();
            return device.Fonts.Count == 0 && picture.ApproximateBytesUsed == 0;
        });
}
