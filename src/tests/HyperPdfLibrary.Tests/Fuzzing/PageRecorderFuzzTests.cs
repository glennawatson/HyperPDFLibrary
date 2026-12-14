// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks appearance state selection, transforms, widget tints and visibility on screen and in print.</summary>
public sealed class PageRecorderFuzzTests
{
    /// <summary>The page side in points.</summary>
    private const int Side = 32;

    /// <summary>Explicit states take priority over field values; missing values select Off.</summary>
    [Test]
    public void NormalAppearanceFollowsTheFieldState() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (gray, rotate) =>
    {
        var pdf = new RenderTestPdf(Side, Side);
        var on = pdf.AddStream("/Subtype /Form /BBox [0 0 1 1] /Matrix [1 0 0 1 5 3]", "0 0 1 1 re f");
        var off = pdf.AddStream("/Subtype /Form /BBox [0 0 0 0] /Matrix [null 0 0 1 5 3]", string.Empty);
        var bad = pdf.AddStream("/Subtype /Form", string.Empty);
        var group = pdf.AddObject("<< /Type /OCG /Name (hidden) >>");
        pdf.CatalogEntries = $"/OCProperties << /OCGs [{group} 0 R] /D << /OFF [{group} 0 R] >> >>";
        var states = $"/AP << /N << /Yes {on} 0 R /Off {off} 0 R >> >>";
        const string rect = "/Rect [1 1 12 13]";
        var entries = new List<string>();
        string[] selected = ["/AS /Yes /V /Off", "/V /Yes", "/Parent << /V (Yes) >>"];
        string[] deselected = ["/V ()", "/Parent << >>", "/V /Absent", string.Empty];
        foreach (var field in selected.Concat(deselected))
        {
            entries.Add($"/Subtype /Widget /FT /Tx /F 20 {rect} {states} {field}");
        }

        entries.AddRange([
            $"/Subtype /Text {rect} /AP << /N {bad} 0 R >>", $"/Subtype /Text /AP << /N {on} 0 R >>", $"/Subtype /Widget {rect} {states} /AS /Absent",
            $"/Subtype /Widget /FT /Tx {rect} /OC {group} 0 R", $"/Subtype /Widget /F 2 {rect}", $"/Subtype /Popup {rect}", "/Subtype /Widget",
            $"/Subtype /Sound {rect}", $"/Subtype /Widget /FT /Tx /F 32 {rect}", $"/Subtype /Text {rect} /AP << /N {on} 0 R >>",
        ]);
        var ids = entries.Select(entry => pdf.AddObject($"<< {entry} >>"));
        pdf.PageEntries = $"/Rotate {(rotate ? "90" : "0")} /Annots [{string.Join(' ', ids.Select(static id => $"{id} 0 R"))} null]";
        using var doc = ManagedTestRegistration.Open(pdf.ToBytes(), null);
        var page = PdfDocumentPages.GetPage(doc, 0);
        var cache = PdfDocumentRendering.GetRenderCache(doc);
        cache.FormHighlight = new(gray, byte.MaxValue);
        var annotations = page.Dictionary.GetArray(KnownName.Annots)!;
        for (var i = 0; i < selected.Length + deselected.Length; i++)
        {
            var form = PageRecorder.GetAppearance(annotations.GetDictionary(i)!, cache.Names);
            if (form is null || (form.RawLength != 0) != (i < selected.Length)
                || !PageRecorder.TryMapAppearance(form.Dictionary, new(1, 1, Side, Side), out var matrix) || matrix == default(Matrix3x2))
            {
                return false;
            }
        }

        using var device = PageRecorder.Begin(cache, page);
        using var content = PageRecorder.RecordContent(cache, page, rotate, out var bytes, out var images);
        using var screen = PageRecorder.RecordAnnotations(cache, page, false, out var screenBytes, out _);
        using var print = PageRecorder.RecordAnnotations(cache, page, true, out var printBytes, out _);
        return content.ApproximateBytesUsed == bytes && images.Length == 0 && screenBytes > 0 && printBytes > 0;
    });
}
