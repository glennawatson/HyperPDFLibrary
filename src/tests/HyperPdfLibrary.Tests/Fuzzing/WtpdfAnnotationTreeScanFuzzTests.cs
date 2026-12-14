// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the enclosing structure type and the label and description of tagged annotations.</summary>
public sealed class WtpdfAnnotationTreeScanFuzzTests
{
    /// <summary>A label held directly by the field.</summary>
    private const string Child = "child";

    /// <summary>A label held by the field's parent.</summary>
    private const string Sibling = "sibling";

    /// <summary>A label belongs to its immediate siblings and its parent, not to more distant descendants.</summary>
    [Test]
    public void OnlyImmediateLabelsBelongToTheField() =>
        Gen.OneOf("Div", "Form", "Span").Sample(static type =>
        {
            var root = WtpdfTableScanFuzzTests.Element(type);
            var parent = WtpdfTableScanFuzzTests.Element(type, root);
            var field = WtpdfTableScanFuzzTests.Element(type, parent);
            var noLabels = !WtpdfAnnotationTreeScan.HasLabel(root) && !WtpdfAnnotationTreeScan.HasLabel(field);
            _ = WtpdfTableScanFuzzTests.Element("Lbl", root);
            var distant = WtpdfAnnotationTreeScan.HasLabel(root) && WtpdfAnnotationTreeScan.HasLabel(parent) && !WtpdfAnnotationTreeScan.HasLabel(field);
            _ = WtpdfTableScanFuzzTests.Element("Lbl", field);
            return noLabels && distant && WtpdfAnnotationTreeScan.HasLabel(field);
        });

    /// <summary>Markup, popups and watermarks have distinct enclosure rules, and an artifact's text does not label content.</summary>
    [Test]
    public void EnclosureAndDescriptionRulesAreIndependent() =>
        Gen.Select(Gen.OneOf("Popup", "Watermark", "Highlight", "Link"), Gen.OneOf("P", "Artifact", "Annot"), Gen.Bool, Gen.Bool)
            .Sample(
                static (subtype, tag, contents, alternate) =>
                {
                    using var doc = StructureDocuments.Open(
                        "/StructTreeRoot << /K 4 0 R >>",
                        $"<< /Type /StructElem /S /{tag} {(alternate ? "/Alt (description)" : string.Empty)} /K [<< /Type /OBJR /Obj 5 0 R >>] >>",
                        $"<< /Subtype /{subtype} {(contents ? "/Contents (other)" : string.Empty)} >>");
                    using var budget = FuzzInputs.Budget();
                    List<PdfWtpdfFinding> findings = [];
                    WtpdfAnnotationTreeScan.Run(doc.Objects, PdfStructureTree.Load(doc), findings, budget.Token);
                    return findings.Exists(static f => f.Clause == "8.9.2.4.9") == (subtype == "Popup")
                        && findings.Exists(static f => f.Clause == "8.9.2.4.16") == (tag == "P" && subtype == "Watermark")
                        && findings.Exists(static f => f.Clause == "8.9.2.3") == (tag == "P" && subtype == "Highlight")
                        && findings.Exists(static f => f.Clause == "8.9.4.2") == (tag != "Artifact" && contents && alternate);
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>A label may be a direct child or a sibling. Additional actions require contents even when a label exists.</summary>
    [Test]
    public void WidgetLabelsMayBeBesideTheField() =>
        Gen.Select(Gen.OneOf("/FT /Tx", "/Parent << >>", string.Empty), Gen.OneOf(Child, Sibling, "none"), Gen.Bool, Gen.Bool, Gen.Bool)
            .Sample(
                static (field, label, extraActions, contents, root) =>
                {
                    using var doc = StructureDocuments.Open(
                        root ? "/StructTreeRoot << /K 5 0 R >>" : "/StructTreeRoot << /K 4 0 R >>",
                        $"<< /Type /StructElem /S /Div /K [5 0 R {(label == Sibling ? "6 0 R" : string.Empty)}] >>",
                        $"<< /Type /StructElem /S /Form /P 4 0 R /K [0 << /Type /OBJR /Obj 7 0 R >> {(label == Child ? "6 0 R" : string.Empty)}] >>",
                        "<< /Type /StructElem /S /Lbl >>",
                        $"<< /Subtype /Widget {field} {(contents ? "/Contents (field)" : string.Empty)} {(extraActions ? "/AA << >>" : string.Empty)} >>");
                    using var budget = FuzzInputs.Budget();
                    List<PdfWtpdfFinding> findings = [];
                    WtpdfAnnotationTreeScan.Run(doc.Objects, PdfStructureTree.Load(doc), findings, budget.Token);
                    var labelled = label == Child || (!root && label == Sibling);
                    return findings.Exists(static f => f.Clause == "8.10.2.3") == (field.Length > 0 && !contents && (extraActions || !labelled));
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>Only text, drawn and file markup types require an Annot enclosure.</summary>
    [Test]
    public void MarkupKindsFollowTheAnnotationSubtype() =>
        Gen.Enum<KnownName>().Sample(static extra =>
        {
            KnownName[] markup =
            [
                KnownName.Text, KnownName.FreeText, KnownName.Highlight, KnownName.Underline, KnownName.Squiggly, KnownName.StrikeOut,
                KnownName.Caret, KnownName.Line, KnownName.Square, KnownName.Circle, KnownName.Polygon, KnownName.PolyLine, KnownName.Stamp,
                KnownName.Ink, KnownName.FileAttachment, KnownName.Redact,
            ];
            return Array.TrueForAll(markup, WtpdfAnnotationTreeScan.IsMarkup) && WtpdfAnnotationTreeScan.IsMarkup(extra) == markup.Contains(extra);
        });
}
