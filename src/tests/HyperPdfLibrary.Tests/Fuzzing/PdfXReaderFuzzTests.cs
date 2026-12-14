// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks recognition of PDF/X version names and the page findings reported for PDF/X-4.</summary>
public sealed class PdfXReaderFuzzTests
{
    /// <summary>The checked PDF/X level with an embedded profile or named registry.</summary>
    private const string PrintLevel = "PDF/X-4";

    /// <summary>A checked finding can establish the outcome; an empty list must never claim all checks passed.</summary>
    [Test]
    public void ConstructedReportRequiresPassingEvidence() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (checkedRule, passed) =>
        {
            var finding = new PdfXFinding("example", passed, "A print check");
            var report = new PdfXReport(PrintLevel, PdfXLevel.X4, checkedRule ? [finding] : [], []);
            return report.IsClaimed && report.AllChecksPassed == (checkedRule && passed);
        });

    /// <summary>The print rules reject encryption, a PDF 2 header, a missing title and a missing trapping declaration independently.</summary>
    [Test]
    public void PrintDocumentRequirementsAreIndependent() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (encrypted, modern, titled, trapped) =>
        {
            var info = $"<< /GTS_PDFXVersion ({PrintLevel}) {(titled ? "/Title (print)" : string.Empty)} {(trapped ? "/Trapped /False" : string.Empty)} >>";
            var bytes = PdfXFixtures.Build(info, string.Empty, PdfXFixtures.TrimPage, PdfXFixtures.Pdf16);
            if (modern)
            {
                "%PDF-2.0"u8.CopyTo(bytes);
            }

            using var doc = PdfDocumentReader.Open(bytes, null);
            if (encrypted)
            {
                doc.Objects.Security = PdfSecurityHandler.CreateNew([], 0, default, 0, false, new(doc.Objects));
            }

            var findings = PdfXReader.Read(doc).Findings;
            return findings.Single(static f => f.Rule == "Encryption").Passed != encrypted && findings.Single(static f => f.Rule == "Title").Passed == titled
                && findings.Single(static f => f.Rule == "Trapped").Passed == trapped && findings.Single(static f => f.Rule == "HeaderVersion").Passed != modern;
        });

    /// <summary>Changing the case of a known version name makes a malformed claim, not a new or supported version.</summary>
    /// <param name="known">The spelling required by the profile.</param>
    /// <param name="level">The level it names.</param>
    [Test]
    [Arguments("PDF/X-1a:2003", PdfXLevel.X1a)]
    [Arguments("PDF/X-2:2003", PdfXLevel.X2)]
    [Arguments("PDF/X-3:2002", PdfXLevel.X3)]
    [Arguments(PrintLevel, PdfXLevel.X4)]
    [Arguments("PDF/X-4p", PdfXLevel.X4p)]
    [Arguments("PDF/X-5pg", PdfXLevel.X5)]
    [Arguments("PDF/X-6n", PdfXLevel.X6)]
    public void KnownNamesAreCaseSensitive(string known, PdfXLevel level) =>
        Gen.Byte.Sample(start =>
        {
            var index = start % known.Length;
            var letter = known[index];
            var otherCase = char.IsAsciiLetterUpper(letter) ? char.ToLowerInvariant(letter) : char.ToUpperInvariant(letter);
            var spelling = string.Concat(known.AsSpan(0, index), otherCase.ToString(), known.AsSpan(index + 1));
            return PdfXReader.Classify(spelling) == (letter == otherCase ? level : PdfXLevel.Malformed);
        });

    /// <summary>A forbidden feature remains reported if the header version or presence of an output intent changes.</summary>
    [Test]
    public void FeatureFindingsAreIndependentOfHeaderAndIntent() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const<Func<PdfXFixtures.ForbiddenCase>>(shape.Pick(PdfXFixtures.ForbiddenContent().ToArray())),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (build, older, intent) =>
            {
                var feature = build();
                var catalog = intent ? $"{feature.Catalog} {PdfXFixtures.RegistryIntent}" : feature.Catalog;
                var bytes = PdfXFixtures.Build(PdfXFixtures.GoodInfo, catalog, feature.Page, older ? PdfXFixtures.Pdf16 : PdfXFixtures.Pdf17, feature.Extras);
                using var document = PdfDocumentReader.Open(bytes, null);
                var report = PdfXReader.Read(document);
                return report.IsClaimed && report.Level == PdfXLevel.X4 && !report.AllChecksPassed
                    && Array.Exists(report.Findings, finding => finding.Rule == feature.Rule && !finding.Passed && finding.Message.Length > 0 && finding.Reference.Length > 0)
                    && Array.Exists(report.Findings, finding => finding.Rule == "HeaderVersion" && finding.Passed == older) && report.NotChecked.Length > 0;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Unchecked claims retain their text without acquiring a passing result, even in a file with valid print geometry.</summary>
    /// <param name="claim">The Info value.</param>
    /// <param name="level">Its recognised level.</param>
    [Test]
    [Arguments("", PdfXLevel.None)]
    [Arguments("PDF/X-Q", PdfXLevel.Malformed)]
    [Arguments("PDF/X-9", PdfXLevel.Unknown)]
    [Arguments("x", PdfXLevel.Malformed)]
    [Arguments("PDF/X-3:2002", PdfXLevel.X3)]
    public void UncheckedLevelsDoNotClaimAPass(string claim, PdfXLevel level) =>
        Gen.Byte.Sample(padding =>
        {
            var spaces = new string(' ', padding);
            var bytes = PdfXFixtures.Build($"<< /GTS_PDFXVersion ({spaces}{claim}{spaces}) >>", string.Empty, PdfXFixtures.TrimPage, PdfXFixtures.Pdf16);
            using var document = PdfDocumentReader.Open(bytes, null);
            using var budget = FuzzInputs.Budget();
            var report = PdfXReader.Read(document, budget.Token);
            return report.Level == level && report.IsClaimed == (claim.Length != 0) && !report.AllChecksPassed && report.NotChecked is [{ Length: > 0 }]
                && report.Claim == (claim.Length == 0 ? null : claim);
        });

    /// <summary>External-profile claims and embedded-profile claims differ only when a named condition lacks both registry and profile.</summary>
    [Test]
    public void OutputConditionsRequireARegistryOrProfile() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (external, registry, profile, condition) =>
        {
            var info = $"<< /GTS_PDFXVersion ({(external ? "PDF/X-4p" : PrintLevel)}) /Trapped /True /Title (print) >>";
            var entries = $"/OutputConditionIdentifier {(condition ? "(job)" : "()")} /RegistryName {(registry ? "(registry)" : "()")} /DestOutputProfile {(profile ? "5 0 R" : "null")}";
            var catalog = $"/OutputIntents [<< /S /GTS_PDFA1 >> << /S /GTS_PDFX {entries} >>]";
            using var document = PdfDocumentReader.Open(PdfXFixtures.Build(info, catalog, PdfXFixtures.TrimPage, PdfXFixtures.Pdf16, MiniPdf.Stream("/N 1", "x")), null);
            var report = PdfXReader.Read(document);
            var expected = condition && (external || registry || profile);
            return report.AllChecksPassed == expected && report.Findings.Single(static f => f.Rule == "OutputIntent").Passed == expected
                && new PdfXFinding("custom", expected, info) == new PdfXFinding("custom", expected, info, string.Empty);
        });
}
