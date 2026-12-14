// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which spelling is written and when a Well-Tagged PDF claim is refused or withdrawn.</summary>
public sealed class PdfDocumentWtpdfFuzzTests
{
    /// <summary>The page for a tagged paragraph can declare reuse, but a figure without alternate text cannot declare accessibility.</summary>
    [Test]
    public void DeclarationRequiresEveryRuleAtTheRequestedLevel() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (paragraph, reuse) =>
        {
            var profile = reuse ? PdfWtpdfProfile.Reuse : PdfWtpdfProfile.Accessibility;
            const string catalog = "/StructTreeRoot 5 0 R /MarkInfo << /Marked true >> /Version /2.0 /Metadata 8 0 R /Lang (en-US)";
            using var document = StructureDocuments.Open(
                catalog,
                "<< /Type /StructElem /S /Document /NS 7 0 R /P 5 0 R /K [6 0 R] >>",
                "<< /Type /StructTreeRoot /K 4 0 R /Namespaces [7 0 R] >>",
                $"<< /Type /StructElem /S /{(paragraph ? "P" : "Figure")} /NS 7 0 R /P 4 0 R /Pg 3 0 R /K 0 >>",
                "<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>",
                MiniPdf.Stream("/Type /Metadata /Subtype /XML", AccessibilityPdfs.Packet(PdfUaClaim.Part2, true, "2024")));
            using var budget = FuzzInputs.Budget();
            var before = PdfDocumentWtpdf.Check(document, budget.Token);
            if (!reuse)
            {
                _ = Assert.Throws<InvalidOperationException>(() => PdfDocumentWtpdf.Declare(document, profile));
                return before.CountFor(profile) > 0 && !PdfDocumentWtpdf.Check(document).DeclaresAccessibility;
            }

            PdfDocumentWtpdf.Declare(document, profile);
            return before.CountFor(profile) == 0 && PdfDocumentWtpdf.Check(document).DeclaresReuse && PdfDocumentWtpdf.Withdraw(document, profile)
                && !PdfDocumentWtpdf.Withdraw(document, profile);
        });

    /// <summary>Withdrawing a legacy spelling never removes the other level.</summary>
    [Test]
    public void AlternateSpellingIsRemovedIndependently() =>
        Gen.Bool.Sample(static reuse =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            PdfDocumentDeclarations.Add(document, new(WtpdfScan.ReuseUriWithSlash, []));
            PdfDocumentDeclarations.Add(document, new(WtpdfScan.AccessibilityUriWithSlash, []));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentWtpdf.Withdraw(document, PdfWtpdfProfile.None));
            var removed = PdfDocumentWtpdf.Withdraw(document, reuse ? PdfWtpdfProfile.Reuse : PdfWtpdfProfile.Accessibility);
            var report = PdfDocumentWtpdf.Check(document);
            return removed && report.DeclaresReuse != reuse && report.DeclaresAccessibility == reuse;
        });
}
