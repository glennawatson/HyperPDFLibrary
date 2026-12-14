// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks generated annotation forms before any renderer draws them.</summary>
public sealed class AnnotationAppearancesFuzzTests
{
    /// <summary>Page length in points.</summary>
    private const int Side = 64;

    /// <summary>Number of distinct colour families in annotation arrays.</summary>
    private const int Channels = 3;

    /// <summary>Point count above the stack allocation threshold for cloudy polygons.</summary>
    private const int LongPolygon = 70;

    /// <summary>Geometry for line, polygon, ink and text-markup subtypes.</summary>
    private const string Geometry = "/L [1 1 15 15] /Vertices [1 1 15 15 1 15] /InkList [[1 1 15 15] [1 15]] /QuadPoints [1 15 15 15 1 1 15 1]";

    /// <summary>Each drawable subtype produces a nonempty cached form with its own bounds, including all attachment and note icons.</summary>
    [Test]
    public void SubtypesProduceCachedForms() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, cloud) =>
    {
        string[] types = ["Square", "Circle", "Polygon", "PolyLine", "Line", "Ink", "Highlight", "StrikeOut", "Underline", "Squiggly", "Link", "Caret", "Redact", "FreeText"];
        var entries = types.Select(static type => $"/Subtype /{type}").ToList();
        foreach (var icon in Enum.GetNames<NoteIcon>())
        {
            entries.Add($"/Subtype /Text /Name /{icon}");
        }

        foreach (var icon in Enum.GetNames<AttachmentIcon>())
        {
            entries.Add($"/Subtype /FileAttachment /Name /{icon}");
        }

        var pdf = new RenderTestPdf(Side, Side);
        var refs = new List<string>();
        var style = cloud ? "/BE << /S /C /I 1 >> /BS << /W 2 /S /D /D [2 3] >> /LE [/OpenArrow /ClosedArrow]" : "/Border [0 0 1 [4 4]] /RD [1 2 3 4]";
        var color = (seed % Channels) switch
        {
            0 => "[0]",
            1 => "[1 0 0]",
            _ => "[0 1 1 0]",
        };
        foreach (var entry in entries)
        {
            var id = pdf.AddObject($"<< /Type /Annot {entry} /Rect [1 1 18 18] /C {color} /IC {color} {style} {Geometry} /Contents (note) >>");
            refs.Add($"{id} 0 R");
        }

        pdf.PageEntries = $"/Annots [{string.Join(' ', refs)}]";
        using var document = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        var page = PdfDocumentPages.GetPage(document, 0);
        var cache = PdfDocumentRendering.GetRenderCache(document);
        var annotations = page.Dictionary.GetArray(KnownName.Annots)!;
        for (var i = 0; i < annotations.Count; i++)
        {
            var context = new AnnotationContext(cache, page, annotations.GetDictionary(i)!);
            var built = AnnotationAppearances.Generate(context);
            if (built is not { } appearance || appearance.Rect.IsEmpty || appearance.Form.RawLength == 0 || AnnotationAppearances.Generate(context) != built
                || !appearance.Form.Dictionary.IsName(KnownName.Subtype, KnownName.Form))
            {
                return false;
            }
        }

        using var renderer = new PdfPageRenderer(document);
        return cache.Appearances.Count == annotations.Count
            && renderer.Prepare(new(0, 1, 0, 0, 0, PdfRenderFlags.Annotations), CancellationToken.None);
    });

    /// <summary>Missing or incomplete geometry prevents a form only for subtypes that need it.</summary>
    [Test]
    public void MissingGeometryUsesSubtypeDefaults() => Gen.Byte.Sample(static value =>
    {
        var side = value + 1;
        var rect = $"/Rect [0 0 {side} {side}]";
        var path = string.Join(' ', Enumerable.Range(0, LongPolygon).Select(i => $"{i} {i % side}"));
        const string cloud = "/BE << /S /C >>";
        const string invisibleBorder = "/Border [0 0 0]";
        string[] drawn =
        [
            "/Subtype /Text", "/Subtype /FileAttachment", "/Subtype /FreeText /Border [0 0 0]",
            $"/Subtype /Link {rect} /BS << /S /U >>", $"/Subtype /Redact {rect}", $"/Subtype /Redact {rect} /QuadPoints []",
            $"/Subtype /Polygon {cloud} /Vertices [{path}]", $"/Subtype /Square {rect} {invisibleBorder}",
            $"/Subtype /Square {rect} /C [0 1]", $"/Subtype /Square {rect} /C [0 1 0 1 0]", $"/Subtype /Square {rect} {invisibleBorder} /IC [1]",
            $"/Subtype /Circle {rect} /BE << /S /S >>", $"/Subtype /Ink {rect} /InkList [1 [] [0 1]]",
            $"/Subtype /Squiggly {rect} /QuadPoints [0 1 1 1 0 0 1 0 2 2 4 2 2 1 4 1]",
        ];
        string[] omitted =
        [
            "/Subtype /Sound", "/Subtype /Unknown", "/Subtype /Widget", "/Subtype /Link", $"/Subtype /Link {rect}",
            $"/Subtype /Link {rect} /Border [0 0]", $"/Subtype /Link {rect} /BS << >> /C []",
            $"/Subtype /Link {rect} {invisibleBorder}", "/Subtype /Ink", "/Subtype /Ink /InkList []",
            $"/Subtype /Ink /InkList [[1 1]] {invisibleBorder}", "/Subtype /Highlight", "/Subtype /Highlight /QuadPoints []",
            "/Subtype /Line", "/Subtype /Line /L [1]", "/Subtype /Caret", $"/Subtype /Caret {rect} /RD [{side} 0 0 0]",
            "/Subtype /Polygon", "/Subtype /Polygon /Vertices [1]", "/Subtype /Redact",
        ];
        var pdf = new RenderTestPdf(Side, Side);
        var ids = drawn.Concat(omitted).Select(entry => pdf.AddObject($"<< {entry} /CA 0.5 >>"));
        pdf.PageEntries = $"/Annots [{string.Join(' ', ids.Select(static id => $"{id} 0 R"))}]";
        using var document = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        var cache = PdfDocumentRendering.GetRenderCache(document);
        var page = PdfDocumentPages.GetPage(document, 0);
        var annotations = page.Dictionary.GetArray(KnownName.Annots)!;
        for (var index = 0; index < annotations.Count; index++)
        {
            var context = new AnnotationContext(cache, page, annotations.GetDictionary(index)!);
            if (AnnotationAppearances.Generate(context).HasValue != (index < drawn.Length))
            {
                throw new InvalidOperationException($"Unexpected appearance for {drawn.Concat(omitted).ElementAt(index)}");
            }
        }

        var empty = new PdfDictionary(null);
        return !ShapePlan.TryRead(empty, out _) && !MarkupPlan.TryRead(empty, out _)
            && FreeTextAppearance.TryRead(empty, out var frame) && frame.Background == PaintColor.None;
    });
}
