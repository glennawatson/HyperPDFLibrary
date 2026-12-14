// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks marked-content IDs and image ownership as content streams are interpreted.</summary>
public sealed class MarkedContentScannerFuzzTests
{
    /// <summary>Inline images count even without a resource dictionary. Named properties and XObjects missing from it do not add content.</summary>
    [Test]
    public void InlineImagesAreCountedWithoutNamedResources() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (artifact, emptyResources) =>
        {
            const string image = "BI /W 1 /H 1 /BPC 8 /CS /G ID X EI";
            var resources = emptyResources ? "/Resources << >>" : string.Empty;
            using var doc = StructureDocuments.OpenPage(string.Empty, resources);
            var content = System.Text.Encoding.ASCII.GetBytes($"/{(artifact ? "Artifact" : "Span")} /Missing BDC {image} EMC /Missing Do {image}");
            List<ScannedMark> marks = [];
            return MarkedContentScanner.Scan(doc, PdfDocumentPages.GetPage(doc, 0), content, marks, out var untagged) && marks.Count == 1 && untagged == (artifact ? 1 : 1 + 1);
        });

    /// <summary>Only a top-level MCID property gives marked content an ID, irrespective of strings, comments or encoded keys.</summary>
    [Test]
    public void OnlyTopLevelIntegerPropertiesSupplyTheId() =>
        Gen.Select(Gen.Int[-1, FuzzInputs.MaximumTokens], Gen.Bool, Gen.OneOf("literal", "nested", "comment", "escaped", "simple", "named", "absent", "boolean")).Sample(static (id, artifact, kind) =>
        {
            var number = id.ToString(CultureInfo.InvariantCulture);
            var properties = kind switch
            {
                "literal" => $"<< /Other (/MCID 99) /MCID {number} >>",
                "nested" => $"<< /Other << /MCID 99 >> /MCID {number} >>",
                "comment" => $"<< % /MCID 99\n /MCID {number} >>",
                "escaped" => $"<< /M#43ID {number} >>",
                "simple" => $"<< /MCID {number} >>",
                "named" => "/Props",
                "absent" => "/Missing",
                _ => "true",
            };
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                $"/Contents 4 0 R /Resources << /Properties << /Props << /MCID {number} >> >> /XObject << /Im 5 0 R >> >>",
                MiniPdf.Stream(string.Empty, $"/{(artifact ? "Artifact" : "Span")} {properties} BDC /Im Do EMC /Im Do"),
                MiniPdf.Stream("/Type /XObject /Subtype /Image", string.Empty));
            var page = PdfDocumentPages.GetPage(doc, 0);
            List<ScannedMark> marks = [];
            var images = MarkedContentScanner.Scan(doc, page, marks, out var untagged);
            var expected = kind is "absent" or "boolean" ? -1 : id;
            return images && marks is [var mark] && mark.Mcid == expected && mark.Tag.Is(artifact ? KnownName.Artifact : KnownName.Span)
                && untagged == 1 + (!artifact && expected < 0 ? 1 : 0);
        });

    /// <summary>A form that paints itself is scanned once.</summary>
    [Test]
    public void SelfPaintingFormsStop() =>
        Gen.Bool.Sample(static image =>
        {
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Contents 4 0 R /Resources << /XObject << /Form 5 0 R /Img 6 0 R >> >>",
                MiniPdf.Stream(string.Empty, "/Artifact BMC /Form Do EMC"),
                MiniPdf.Stream("/Subtype /Form", image ? "/Img Do /Form Do" : "/Form Do"),
                MiniPdf.Stream("/Subtype /Image", string.Empty));
            List<ScannedMark> marks = [];
            return MarkedContentScanner.Scan(doc, PdfDocumentPages.GetPage(doc, 0), marks) == image && marks.Count == 1;
        });

    /// <summary>Forms consult their own resources before their enclosing resources. Hidden or missing images paint nothing.</summary>
    [Test]
    public void NestedFormsUseTheNearestVisibleImage() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (overrideImage, hidden, missing, recursive) =>
        {
            const string layer = "/OCProperties << /OCGs [7 0 R] /D << /OFF [7 0 R] >> >>";
            using var doc = StructureDocuments.OpenPage(
                layer,
                "/Contents 4 0 R /Resources << /XObject << /Form 5 0 R /Img 6 0 R >> >>",
                MiniPdf.Stream(string.Empty, "/Artifact BMC /Form Do EMC"),
                MiniPdf.Stream(
                    overrideImage ? "/Subtype /Form /Resources << /XObject << /Img 8 0 R >> >>" : "/Subtype /Form",
                    $"{(recursive ? "/Form Do " : string.Empty)}{(missing ? "/Absent Do" : "/Img Do")}"),
                MiniPdf.Stream(hidden ? "/Subtype /Image /OC 7 0 R" : "/Subtype /Image", string.Empty),
                "<< /Type /OCG /Name (layer) >>",
                MiniPdf.Stream("/Subtype /PS", string.Empty));
            List<ScannedMark> marks = [];
            return MarkedContentScanner.Scan(doc, PdfDocumentPages.GetPage(doc, 0), marks) == (!overrideImage && !missing && !hidden) && marks.Count == 1;
        });
}
