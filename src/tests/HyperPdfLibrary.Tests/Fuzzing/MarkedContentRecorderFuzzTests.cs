// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which drawings in a Type 3 character procedure belong to the glyph rather than the page.</summary>
public sealed class MarkedContentRecorderFuzzTests
{
    /// <summary>A font with inverted vertical metrics has no usable em height. Its recorded size is the requested size, not the transformed height.</summary>
    [Test]
    public void InvertedFontMetricsDoNotScaleThePointSize() =>
        Gen.Select(Gen.Byte[1, byte.MaxValue], Gen.Bool).Sample(static (size, inverted) =>
        {
            const int scale = 2;
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Resources << /Font << /F 4 0 R >> >> /Contents 5 0 R",
                $"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /FontDescriptor << /Ascent {(inverted ? "-500" : "500")} /Descent 100 >> >>",
                MiniPdf.Stream(string.Empty, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"BT /F {size} Tf 1 0 0 {scale} 0 0 Tm (x) Tj ET")));
            var marked = MarkedContentRecorder.Record(doc, PdfDocumentPages.GetPage(doc, 0));
            const float tolerance = 0.001F;
            return marked.Glyphs is [var glyph] && Math.Abs(glyph.FontSize - (inverted ? size : size * scale)) < tolerance;
        });

    /// <summary>A missing mark leaves the cursor unchanged. A match skips intervening tags only inside the lookahead window.</summary>
    [Test]
    public void MatchingIsBoundedAndForwardOnly() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (distance, value) =>
        {
            const int window = 64;
            using var doc = StructureDocuments.Open(string.Empty);
            var marks = Enumerable.Repeat(new ScannedMark(KnownName.P, -1, null), distance + 1).ToArray();
            marks[^1] = new(KnownName.Span, value, null);
            var next = 0;
            var match = MarkedContentRecorder.Match(marks, doc.Objects.Names, "Span"u8, ref next);
            return distance < window ? next == marks.Length && match.Mcid == value : next == 0 && match.Mcid == -1;
        });

    /// <summary>Clipping, group boundaries and shadings leave a child picture empty. Recording an image does not retain its pixel storage.</summary>
    [Test]
    public void NonTextPaintDoesNotRetainPictures() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (edge, mask) =>
        {
            const int shadingObject = 4;
            using var doc = StructureDocuments.Open(string.Empty, "<< /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 1] >>");
            var shading = PdfShading.Parse(PdfValue.FromDictionary(StructureDocuments.Dictionary(doc, shadingObject)), null)!;
            using var pixel = ManagedTestRegistration.CreateServices().Backend.CreateImage(new(1, 1, PdfImagePixelFormat.Gray8), [edge], 1);
            var recorder = new MarkedContentRecorder();
            var bounds = new PdfRect(0, 0, edge + 1, edge + 1);
            var path = new PdfPathBuilder();
            path.AddRect(bounds);
            var state = new GraphicsState();
            recorder.Clip(path.Detach(), mask, System.Numerics.Matrix3x2.Identity);
            recorder.BeginGroup(default);
            recorder.DrawImage(pixel, mask, false, ref state);
            recorder.PaintShading(shading, ref state);
            recorder.EndGroup(default);
            using var child = recorder.CreatePictureDevice(bounds);
            using var picture = child.Finish();
            return !recorder.ReadsImagePixels && !recorder.RetainsPaths && picture.ApproximateBytesUsed == 0;
        });

    /// <summary>A Type 3 character may use text, paths and images to draw its shape. None add glyphs, pictures or untagged paths to the page.</summary>
    [Test]
    public void Type3CharacterDrawingsAreNotSeparatePageObjects() =>
        Gen.Select(Gen.OneOf("0 0 8 8 re f", "0 0 m 8 8 l S", "/Im Do", "BT /Roman 1 Tf (x) Tj ET"), Gen.Bool).Sample(static (drawing, tagged) =>
        {
            const string run = "BT /T 10 Tf (A) Tj ET";
            var content = tagged ? $"/P << /MCID 0 >> BDC {run} EMC" : run;
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Resources << /Font << /T 4 0 R >> >> /Contents 5 0 R",
                """
                << /Type /Font /Subtype /Type3 /FirstChar 65 /LastChar 65 /Widths [500] /FontBBox [0 0 500 500] /FontMatrix [0.001 0 0 0.001 0 0]
                /CharProcs << /A 6 0 R >> /Encoding << /Type /Encoding /Differences [65 /A] >>
                /Resources << /Font << /Roman << /Subtype /Type1 /BaseFont /Helvetica >> >> /XObject << /Im 7 0 R >> >> >>
                """,
                MiniPdf.Stream(string.Empty, content),
                MiniPdf.Stream(string.Empty, $"500 0 d0 /Span << /Lang (1-invalid) >> BDC {drawing} EMC"),
                MiniPdf.Stream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray", "X"));
            var marked = MarkedContentRecorder.Record(doc, PdfDocumentPages.GetPage(doc, 0));
            return marked.Glyphs.Length == 1 && marked.Glyphs[0].Mcid == (tagged ? 0 : -1) && !marked.HasImages && marked.Images.IsEmpty
                && marked.InvalidLanguageCount == 0 && marked.UntaggedGraphicCount == 0;
        });
}
