// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks annotation reachability, glyph visibility and table label counts on a page.</summary>
public sealed class AccessibilityPageScanFuzzTests
{
    /// <summary>Only tables with a backing tag are checked, once per element. The page filter accepts both explicit and unspecified page numbers.</summary>
    [Test]
    public void EachTaggedTableProducesAtMostOneFinding() =>
        Gen.OneOf(-1, 0, 1).Sample(static selectedPage =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var findings = new AccessibilityFindings([], new int[PdfAccessibilityMessages.CodeCount]);
            var state = new AccessibilityPageState(doc, null, null, [selectedPage], null, findings, [], budget.Token);
            var table = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, 0) { Element = WtpdfTableScanFuzzTests.Element("Table") };
            table.Add(new(PdfSemanticRole.TableHeaderCell, PdfNodeOrigin.Tagged, 0));
            table.Add(new(PdfSemanticRole.TableCell, PdfNodeOrigin.Tagged, 0));
            table.Add(new(PdfSemanticRole.Table, PdfNodeOrigin.Inferred, 0));
            AccessibilityPageScan.CheckTableNodes(ref state, table, 0);
            AccessibilityPageScan.CheckTableNodes(ref state, table, 0);
            _ = AccessibilityPageScan.Check(ref state, 0);
            return findings.Counts[(int)PdfAccessibilityCode.TableCellNoHeader] == 1;
        });

    /// <summary>Direct link and widget annotations have no object reference in the tree, even when other elements are tagged.</summary>
    [Test]
    public void DirectAnnotationsWithoutOwnersAreNotTagged() =>
        Gen.Bool.Sample(static widget =>
        {
            using var doc = StructureDocuments.OpenPage("/StructTreeRoot << /K [] >>", $"/Annots [<< /Subtype /{(widget ? "Widget" : "Link")} >>]");
            using var budget = FuzzInputs.Budget();
            var report = PdfAccessibilityReader.Read(doc, budget.Token);
            return report.GetCount(widget ? PdfAccessibilityCode.FormFieldNotTagged : PdfAccessibilityCode.LinkNotTagged) == 1;
        });

    /// <summary>Unknown subtypes are ordinary annotations unless their flags hide them.</summary>
    [Test]
    public void SubtypesAndVisibilityControlClassification() =>
        Gen.Int.Sample(static flags =>
        {
            const int hiddenOrNoView = 34;
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.F, PdfValue.FromInteger(flags));
            foreach (var name in Enum.GetValues<KnownName>())
            {
                dictionary.Set(KnownName.Subtype, PdfValue.FromName(name));
                var expected = name switch
                {
                    KnownName.Link => AnnotationKind.Link,
                    KnownName.Widget => AnnotationKind.Widget,
                    KnownName.Popup or KnownName.PrinterMark or KnownName.TrapNet => AnnotationKind.Skipped,
                    _ => AnnotationKind.Other,
                };
                if (AccessibilityPageScan.Classify(dictionary) != ((flags & hiddenOrNoView) == 0 ? expected : AnnotationKind.Skipped))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>The first header labels cells below it. Reading twice in a transaction must not reuse visited tables.</summary>
    [Test]
    public void TableHeadersAreCheckedOncePerReport() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (above, header) =>
        {
            var type = header ? "TH" : "TD";
            var spec = AccessibilityStructureTests.Table("/A << /O /Table /Scope /Column >>", above ? type : "TD", above ? "TD" : type);
            using var doc = PdfDocumentReader.Open(AccessibilityPdfs.Build(spec), null);
            using var budget = FuzzInputs.Budget();
            using var transaction = StoreTransactions.BeginTransaction(doc.Objects, "Read tagged tables");
            const int reads = 2;
            for (var index = 0; index < reads; index++)
            {
                var report = PdfAccessibilityReader.Read(doc, budget.Token);
                if (report.GetCount(PdfAccessibilityCode.TableCellNoHeader) != (header && !above ? 1 : 0) || report.GetCount(PdfAccessibilityCode.TableNoHeaderCells) != (header ? 0 : 1))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Visible text and paths are counted only outside artifacts and tagged content. Language applies even to an empty marked section.</summary>
    [Test]
    public void MarkedContentSeparatesDecorationFromReadingContent() =>
        Gen.Select(Gen.OneOf("A", " "), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (text, artifact, draw, valid) =>
        {
            var textRun = $"BT /F1 12 Tf 8 8 Td ({text}) Tj ET";
            var content = $"{textRun} {(draw ? "0 0 8 8 re f" : string.Empty)}";
            var spec = new AccessibilitySpec { Content = $"/P << /MCID 0 /Lang ({(valid ? "en" : "1-en")}) >> BDC {textRun} EMC {(artifact ? $"/Artifact BMC {content} EMC" : content)}" };
            using var doc = PdfDocumentReader.Open(AccessibilityPdfs.Build(spec), null);
            using var budget = FuzzInputs.Budget();
            var report = PdfAccessibilityReader.Read(doc, budget.Token);
            var page = report.Pages[0];
            var visible = text != " ";
            var matches = page.UntaggedGlyphs == (!artifact && visible ? 1 : 0) && page.ArtifactGlyphs == (artifact && visible ? 1 : 0)
                && page.UntaggedGraphics == (!artifact && draw ? 1 : 0) && report.GetCount(PdfAccessibilityCode.LanguageInvalid) == (valid ? 0 : 1)
                && report.GetCount(PdfAccessibilityCode.UntaggedContent) == (!artifact && (draw || visible) ? 1 : 0);
            if (!matches)
            {
                throw new InvalidOperationException($"{page}, findings: {string.Join(", ", report.Findings.Select(static finding => finding.Code))}");
            }
        });

    /// <summary>The tree supplies owners for indirect annotations. Only PDF/UA-1 prohibits image-map links and reference XObjects.</summary>
    [Test]
    public void PageFindingsUseAnnotationOwnersAndClaim() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (partTwo, tagged, correctType, labelled) =>
        {
            var tree = tagged ? "/StructTreeRoot << /K [7 0 R 8 0 R 9 0 R] >>" : string.Empty;
            var part = partTwo ? PdfUaClaim.Part2 : PdfUaClaim.Part1;
            using var doc = StructureDocuments.OpenPage(
                $"/Metadata 10 0 R {tree}",
                "/Annots [4 0 R 5 0 R 6 0 R << /Subtype /Stamp >> << /Subtype /Popup >> << /Subtype /PrinterMark >> << /Subtype /TrapNet >>] /Resources << /XObject << /Im 11 0 R /Other true >> >>",
                $"<< /Subtype /Link /A << /S /URI /IsMap true >> {(labelled ? "/Contents (link)" : string.Empty)} >>",
                $"<< /Subtype /Widget {(labelled ? "/TU (label)" : string.Empty)} >>",
                "<< /Subtype /Square >>",
                $"<< /Type /StructElem /S /{(correctType ? "Link" : "P")} /K << /Type /OBJR /Obj 4 0 R >> >>",
                $"<< /Type /StructElem /S /{(correctType ? "Form" : "P")} /K << /Type /OBJR /Obj 5 0 R >> >>",
                $"<< /Type /StructElem /S /{(correctType ? "Annot" : "P")} /K << /Type /OBJR /Obj 6 0 R >> >>",
                MiniPdf.Stream("/Type /Metadata /Subtype /XML", AccessibilityPdfs.Packet(part, true)),
                MiniPdf.Stream("/Subtype /Form /Ref << >>", "q Q"));
            using var budget = FuzzInputs.Budget();
            var report = PdfAccessibilityReader.Read(doc, budget.Token);
            return report.GetCount(PdfAccessibilityCode.LinkNotTagged) == (tagged && !correctType ? 1 : 0)
                && report.GetCount(PdfAccessibilityCode.FormFieldNotTagged) == (tagged && !correctType ? 1 : 0)
                && report.GetCount(PdfAccessibilityCode.LinkNoDescription) == (labelled ? 0 : 1) && report.GetCount(PdfAccessibilityCode.FormFieldNoLabel) == (labelled ? 0 : 1)
                && report.GetCount(PdfAccessibilityCode.LinkIsMap) == (partTwo ? 0 : 1) && report.GetCount(PdfAccessibilityCode.TrapNetAnnotation) == (partTwo ? 0 : 1)
                && report.GetCount(PdfAccessibilityCode.ReferenceXObject) == (partTwo ? 0 : 1) && report.GetCount(PdfAccessibilityCode.AnnotationNotTagged) == (tagged ? 1 : 0);
        });

    /// <summary>An unmapped glyph is visible unless its known text consists entirely of whitespace.</summary>
    [Test]
    public void VisibilityFollowsUnicodeWhitespace() =>
        Gen.OneOf(Gen.String, Gen.OneOf(string.Empty, " \t\r\n", "\u2002", " \u00a0x")).Sample(static text =>
            AccessibilityPageScan.IsVisible(text) == (text.Length == 0 || !string.IsNullOrWhiteSpace(text)));

    /// <summary>W and A become valid alternatives to S in PDF/UA-2; a page with no reachable annotations needs no tab order.</summary>
    [Test]
    public void TabOrderDependsOnClaimAndReachability() =>
        Gen.Select(Gen.OneOf("W", "A", "S", "R"), Gen.OneOf<int?>(null, 1, PdfUaClaim.Part2), Gen.Byte).Sample(static (tabs, part, count) =>
        {
            using var doc = StructureDocuments.Open($"/Tabs /{tabs}");
            var allowed = tabs == "S" || (part == PdfUaClaim.Part2 && tabs is "W" or "A");
            return AccessibilityPageScan.NeedsStructureTabs(doc.Catalog, tabs == "S", part, count) == (count != 0 && !allowed);
        });

    /// <summary>An alternate description labels the widget directly. Otherwise the nearest named field supplies the tooltip.</summary>
    [Test]
    public void WidgetLabelComesFromItsNamedFieldOrOwner() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf(null, string.Empty, "label")).Sample(static (named, tooltip, alt) =>
        {
            using var doc = StructureDocuments.Open($"/Parent << /T (parent) /TU (label) >> {(named ? "/T (child)" : string.Empty)} {(tooltip ? "/TU (local)" : string.Empty)}");
            var owner = new PdfStructureElement(doc.Catalog, default, null) { AlternateText = alt };
            return AccessibilityPageScan.HasFieldLabel(doc.Catalog, owner) == (alt is not null || !named || tooltip);
        });

    /// <summary>Only a URI action with IsMap true is treated as an image map.</summary>
    [Test]
    public void ImageMapRequiresUriActionAndBoolean() =>
        Gen.Select(Gen.OneOf("URI", "GoTo", string.Empty), Gen.OneOf("true", "false", "null")).Sample(static (kind, map) =>
        {
            using var doc = StructureDocuments.Open(kind.Length == 0 ? string.Empty : $"/A << /S /{kind} /IsMap {map} >>");
            return AccessibilityPageScan.UsesImageMap(doc.Objects.Names, doc.Catalog) == (kind == "URI" && map == "true");
        });

    /// <summary>Nested tables are counted separately, and a header in the nested table cannot label an outer cell.</summary>
    [Test]
    public void EachTableOwnsItsCells() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (outerHeader, labelled) =>
        {
            var outer = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, 0);
            var nested = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, 0);
            var header = new PdfSemanticNode(PdfSemanticRole.TableHeaderCell, PdfNodeOrigin.Tagged, 0);
            var data = new PdfSemanticNode(PdfSemanticRole.TableCell, PdfNodeOrigin.Tagged, 0);
            outer.Add(nested);
            (outerHeader ? outer : nested).Add(header);
            outer.Add(data);
            if (labelled)
            {
                data.AddHeader(header);
            }

            nested.Add(new(PdfSemanticRole.TableCell, PdfNodeOrigin.Tagged, 0));
            var hasHeader = false;
            return AccessibilityPageScan.CountUnlabelledCells(outer, true, ref hasHeader) == (labelled ? 0 : 1) && hasHeader == outerHeader;
        });
}
