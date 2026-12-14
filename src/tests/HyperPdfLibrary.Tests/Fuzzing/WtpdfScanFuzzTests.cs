// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks structural requirements on generated tags independently of the rest of the document.</summary>
public sealed class WtpdfScanFuzzTests
{
    /// <summary>The tag identifying a footnote or endnote.</summary>
    private const string Footnote = "FENote";

    /// <summary>The tag identifying a caption.</summary>
    private const string Caption = "Caption";

    /// <summary>Only a single Document in the standard namespace satisfies the root requirement.</summary>
    [Test]
    public void RootRequiresExactlyOneStandardDocument() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (single, document, modern) =>
        {
            using var doc = StructureDocuments.Open(
                $"/StructTreeRoot << /K [{(single ? "4 0 R" : "4 0 R 5 0 R")}] >>",
                $"<< /Type /StructElem /S /{(document ? "Document" : "Div")} {(modern ? "/NS 6 0 R" : string.Empty)} >>",
                "<< /Type /StructElem /S /P >>",
                $"<< /Type /Namespace /NS ({PdfStructureTypes.Pdf20Namespace}) >>");
            using var budget = FuzzInputs.Budget();
            var report = WtpdfScan.Check(doc, budget.Token);
            return Array.Exists(report.Findings, static finding => finding.Clause == "8.2.5.2") != (single && document && modern);
        });

    /// <summary>Near matches to a standard tag are custom tags and do not trigger that standard tag's rules.</summary>
    [Test]
    public void CustomTagNamesDoNotMatchStandardTagPrefixes() =>
        Gen.OneOf("Form", Footnote, "TOCI", "Table", "Ruby", "Warichu", Caption).Sample(static standard =>
        {
            List<PdfWtpdfFinding> findings = [];
            for (var index = 0; index < standard.Length; index++)
            {
                var chars = standard.ToCharArray();
                chars[index] = '_';
                WtpdfScan.CheckElement(WtpdfTableScanFuzzTests.Element(new(chars)), findings);
            }

            return findings.Count == 0;
        });

    /// <summary>Both spellings of a WTPDF declaration are read, but claiming the accessibility profile does not waive PDF/UA-2.</summary>
    [Test]
    public void DeclarationsAndUaConformanceAreIndependent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (reuse, slash, version, valid) =>
        {
            var uri = reuse ? WtpdfScan.ReuseUri : WtpdfScan.AccessibilityUri;
            if (slash)
            {
                uri = reuse ? WtpdfScan.ReuseUriWithSlash : WtpdfScan.AccessibilityUriWithSlash;
            }

            const string end = "</rdf:Description>";
            var declaration = $"""
                <d:declarations xmlns:d="http://pdfa.org/declarations/"><rdf:Bag><rdf:li rdf:parseType="Resource">
                <d:conformsTo>{uri}</d:conformsTo></rdf:li></rdf:Bag></d:declarations>
                """;
            var packet = AccessibilityPdfs.Packet(PdfUaClaim.Part2, valid, "2024").Replace(end, declaration + end, StringComparison.Ordinal);
            var spec = new AccessibilitySpec
            {
                Xmp = packet,
                CatalogExtra = version ? "/Version /2.0" : string.Empty,
                Pdf20Root = true,
                Content = string.Empty,
                Layout = static (_, _) => string.Empty,
            };
            using var doc = PdfDocumentReader.Open(AccessibilityPdfs.Build(spec), null);
            using var budget = FuzzInputs.Budget();
            var report = WtpdfScan.Check(doc, budget.Token);
            if (report.DeclaresReuse != reuse || report.DeclaresAccessibility == reuse || Array.Exists(report.Findings, static f => f.Clause == "6") != (!valid || !version))
            {
                var accessibility = PdfAccessibilityReader.Read(doc, budget.Token);
                var codes = string.Join(", ", accessibility.Findings.Select(static finding => finding.Code));
                throw new InvalidOperationException($"Declarations: reuse={report.DeclaresReuse}, accessibility={report.DeclaresAccessibility}. Findings: {codes}");
            }
        });

    /// <summary>Only the obsolete H and Note spellings trigger the rules directing authors to numbered headings and FENote.</summary>
    [Test]
    public void ReplacedTagsHaveDistinctFindings() =>
        Gen.OneOf("H", "Note", "H1", Footnote, "TOCI", "Table", "Form").Sample(static name =>
        {
            var tag = WtpdfTableScanFuzzTests.Element(name);
            List<PdfWtpdfFinding> findings = [];
            WtpdfScan.CheckElement(tag, findings);
            return findings.Exists(static f => f.Clause == "8.2.5.12") == (name == "H") && findings.Exists(static f => f.Clause == "8.2.5.14.1") == (name is "Note" or Footnote);
        });

    /// <summary>Each caption must itself be first or last. A different caption at an edge cannot excuse an interior one.</summary>
    [Test]
    public void CaptionsAreCheckedByPositionNotType() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (before, after, siblingsAreCaptions) =>
        {
            var parent = WtpdfTableScanFuzzTests.Element("Figure");
            var sibling = siblingsAreCaptions ? Caption : "P";
            if (before)
            {
                _ = WtpdfTableScanFuzzTests.Element(sibling, parent);
            }

            var caption = WtpdfTableScanFuzzTests.Element(Caption, parent);
            if (after)
            {
                _ = WtpdfTableScanFuzzTests.Element(sibling, parent);
            }

            List<PdfWtpdfFinding> findings = [];
            WtpdfScan.CheckElement(caption, findings);
            WtpdfScan.CheckElement(WtpdfTableScanFuzzTests.Element(Caption), findings);
            return findings.Count == (before && after ? 1 : 0) && findings.TrueForAll(static f => f.Clause == "8.2.5.27");
        });

    /// <summary>A labelled list uses its own numbering in preference to the nearest ancestor's.</summary>
    [Test]
    public void ListLabelsInheritNearestNumbering() =>
        Gen.Select(Gen.Bool, Gen.OneOf(string.Empty, "None", "Decimal"), Gen.OneOf(string.Empty, "None", "Disc")).Sample(static (labelled, local, inherited) =>
        {
            var parent = WtpdfTableScanFuzzTests.Element("Div");
            parent.Attributes = PdfStructureAttributes.None with { ListNumbering = inherited };
            var list = WtpdfTableScanFuzzTests.Element("L", parent);
            list.Attributes = PdfStructureAttributes.None with { ListNumbering = local };
            var item = WtpdfTableScanFuzzTests.Element("LI", list);
            _ = WtpdfTableScanFuzzTests.Element(labelled ? "Lbl" : "LBody", item);
            List<PdfWtpdfFinding> findings = [];
            WtpdfScan.CheckElement(list, findings);
            var numbering = local.Length == 0 ? inherited : local;
            return findings.Exists(static f => f.Clause == "8.2.5.25") == (labelled && numbering is "" or "None");
        });

    /// <summary>Ruby and Warichu sequences accept only the complete child lists in the specified order, ignoring content items.</summary>
    /// <param name="role">The parent tag.</param>
    /// <param name="sequence">The ordered child tags.</param>
    /// <param name="clause">The rule reference.</param>
    [Test]
    [Arguments("Ruby", "RB RT", "8.2.5.23")]
    [Arguments("Ruby", "RB RP RT RP", "8.2.5.23")]
    [Arguments("Warichu", "WP WT WP", "8.2.5.24")]
    public void PhoneticAnnotationsRequireTheirOrderedParts(string role, string sequence, string clause) =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample((position, remove) =>
        {
            var parts = sequence.Split(' ');
            var omit = remove ? position % parts.Length : -1;
            var tag = WtpdfTableScanFuzzTests.Element(role);
            for (var index = 0; index < parts.Length; index++)
            {
                if (index != omit)
                {
                    _ = WtpdfTableScanFuzzTests.Element(parts[index], tag);
                }
            }

            List<PdfWtpdfFinding> findings = [];
            WtpdfScan.CheckElement(tag, findings);
            return findings.Exists(f => f.Clause == clause) == remove;
        });

    /// <summary>A math tag supplies the formula's description only as its child, and requires a formula parent of its own.</summary>
    [Test]
    public void MathTagsHaveAFormulaParent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (inFormula, math, alternate) =>
        {
            var formula = WtpdfTableScanFuzzTests.Element("Formula");
            formula.AlternateText = alternate ? "expression" : null;
            var child = WtpdfTableScanFuzzTests.Element("custom", inFormula ? formula : null);
            child.RawType = math ? "math" : "custom";
            List<PdfWtpdfFinding> findings = [];
            WtpdfScan.CheckElement(formula, findings);
            WtpdfScan.CheckElement(child, findings);
            return findings.Exists(static f => f.Clause == "8.2.5.29.2") == (!alternate && !(inFormula && math))
                && findings.Exists(static f => f.Clause == "8.2.5.29.1") == (!inFormula && math);
        });
}
