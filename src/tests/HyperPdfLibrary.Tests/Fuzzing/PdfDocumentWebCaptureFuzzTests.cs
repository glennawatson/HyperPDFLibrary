// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that both web capture name trees refer to the same content sets.</summary>
public sealed class PdfDocumentWebCaptureFuzzTests
{
    /// <summary>The number of generated content set identifiers.</summary>
    private const int Samples = 100;

    /// <summary>The source dictionary used in both encodings.</summary>
    private const string Source = "<< /AU (file) /S 1 >>";

    /// <summary>The allowed difference when reading the version as a real number.</summary>
    private const double VersionTolerance = 0.000001;

    /// <summary>Either tree alone identifies a capture; a missing spider dictionary gives version zero.</summary>
    [Test]
    public void EmptyAndIndependentTreesAreDistinguished() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (hasIds, hasUrls, spider, named) =>
        {
            var ids = named && hasIds;
            var urls = named && hasUrls;
            var idTree = ids ? "/IDS << /Names [(key) 4 0 R] >>" : string.Empty;
            var urlTree = urls ? "/URLS << /Names [(url) 4 0 R] >>" : string.Empty;
            var names = named ? $"/Names << {idTree} {urlTree} >>" : string.Empty;
            using var doc = StructureDocuments.Open($"{names} {(spider ? "/SpiderInfo << >>" : string.Empty)}", "<< >>");
            var capture = PdfDocumentWebCapture.GetWebCapture(doc);
            return (capture is null) == (!ids && !urls && !spider) && (capture is null || (capture.ContentSets.Length == (ids || urls ? 1 : 0)
                && Math.Abs(capture.Version) < VersionTolerance)) && PdfDocumentWebCapture.GetWebCaptureId(doc, PdfDocumentPages.GetPage(doc, 0)) is null;
        });

    /// <summary>Shared and cyclic part children are read once; the page and its root describe the same range.</summary>
    [Test]
    public void PartRangesAndMetadataSurviveNestedChildren() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (group, node, endpoint) =>
        {
            var child = group ? "[null 5 0 R 5 0 R]" : "5 0 R null";
            using var doc = StructureDocuments.OpenPage(
                "/DPartRoot << /DPartRootNode 4 0 R /NodeNameList [/Book 0 /Leaf] >>",
                node ? "/DPart 5 0 R" : string.Empty,
                $"<< /DParts [{child} 4 0 R] >>",
                $"<< /Start 3 0 R {(endpoint ? "/End 3 0 R" : string.Empty)} /DPM << /Color /Red /IsOn true /Unknown [] >> >>");
            var root = PdfDocumentWebCapture.GetDocumentParts(doc)!;
            var part = root.Root!.Children.Single();
            var direct = PdfDocumentWebCapture.GetDocumentPart(doc, PdfDocumentPages.GetPage(doc, 0));
            return root.NodeNames.SequenceEqual(["Book", "Leaf"]) && part.StartPage == 0 && part.EndPage == 0 && part.Metadata["Color"] == "Red"
                && !part.Metadata.ContainsKey("Unknown") && part.Metadata["IsOn"] == "true" && (node ? ReferenceEquals(direct?.Dictionary, part.Dictionary) : direct is null);
        });

    /// <summary>A capture with more sets than the reader limit returns the first distinct sets only.</summary>
    [Test]
    public void ContentSetLimitAppliesToAWholeTree() =>
        Gen.Byte.Sample(
            static extra =>
            {
                using var doc = StructureDocuments.Open("/Names << /URLS << /Names [(url) 4 0 R] >> >>", "[]");
                const int arrayNumber = 4;
                var values = StoreReading.GetObject(doc.Objects, new(arrayNumber, 0)).AsArray()!;
                for (var i = 0; i <= PdfDocumentWebCapture.MaxContentSets + extra; i++)
                {
                    values.Add(PdfValue.FromDictionary(new(doc.Objects)));
                }

                var capture = PdfDocumentWebCapture.GetWebCapture(doc)!;
                return capture.UrlEntryCount == 1 && capture.ContentSets.Length == PdfDocumentWebCapture.MaxContentSets;
            },
            iter: 1);

    /// <summary>A set listed in both trees appears once, with the page's binary identifier and its ordered sources.</summary>
    [Test]
    public void DuplicatedSetsKeepOneIdentity() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(
            static (id, arraySource) =>
            {
                var hex = Convert.ToHexString(id);
                using var document = StructureDocuments.OpenPage(
                    "/SpiderInfo << /V 1 >> /Names << /IDS << /Names [(key) [4 0 R false]] >> /URLS << /Names [(url) 4 0 R] >> >>",
                    $"/ID <{hex}>",
                    $"<< /ID <{hex}> /S /SPS /CT (text/plain) /O [3 0 R] /SI {(arraySource ? $"[0 {Source}]" : Source)} >>");
                var web = PdfDocumentWebCapture.GetWebCapture(document)!;
                var set = web.ContentSets.Single();
                var location = set.Sources.Single();
                return Math.Abs(web.Version - 1) < VersionTolerance && web.IdEntryCount == 1 && web.UrlEntryCount == 1
                    && set.Id.AsSpan().SequenceEqual(id) && set.Subtype == "SPS" && set.ContentType == "text/plain" && set.ObjectCount == 1
                    && location.Url == "file" && location.Type == 1 && location.Timestamp is null && location.Expires is null
                    && PdfDocumentWebCapture.GetWebCaptureId(document, PdfDocumentPages.GetPage(document, 0)).AsSpan().SequenceEqual(id);
            },
            iter: Samples);
}
