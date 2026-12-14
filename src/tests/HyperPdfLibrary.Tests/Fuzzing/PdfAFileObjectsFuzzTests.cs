// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which entries in a file's cross-reference table have readable object syntax.</summary>
public sealed class PdfAFileObjectsFuzzTests
{
    /// <summary>An object in a missing or incomplete container has no syntax to check. A readable container contributes findings for its members.</summary>
    [Test]
    public void ObjectStreamEntriesRequireCountAndFirst() =>
        Gen.OneOf("missing", "count", "offset", "valid", "broken").Sample(static kind =>
        {
            const int container = 4;
            const int packedNumber = 65;
            var metadata = kind switch { "count" => "/First 5", "offset" => "/N 1", _ => "/N 1 /First 5" };
            var body = kind == "missing" ? "null" : MiniPdf.Stream(metadata, kind == "broken" ? "65 0 [" : "65 0 <ZZ>");
            using var doc = StructureDocuments.Open(string.Empty, body);
            doc.Objects.XrefState.Set(packedNumber, XrefEntryType.Compressed, container, 0);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            PdfAFileObjects.Check(scan);
            return (scan.Context.FailureOf(PdfARule.HexStringCharacters) is not null) == (kind == "valid") && scan.Findings.Count == 0;
        });

    /// <summary>Syntax findings from an unreadable header are discarded; an address outside the header-relative file is skipped.</summary>
    [Test]
    public void InvalidObjectLocationsDoNotContributeFindings() =>
        Gen.OneOf(0, 1, byte.MaxValue).Sample(static offset =>
        {
            using var doc = PdfAXrefSectionsFuzzTests.Open(" leading text instead of an indirect object");
            doc.Objects.HeaderOffset = offset;
            doc.Objects.XrefState.Set(1, XrefEntryType.InFile, 0, 0);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            PdfAFileObjects.Check(scan);
            return scan.Context.FailureOf(PdfARule.IndirectObjectSpacing) is null && scan.Findings.Count == 0;
        });

    /// <summary>An entry that points at or past the end of the file has no object to check.</summary>
    [Test]
    public void EntriesPastTheEndOfTheFileAreSkipped() =>
        Gen.Int[0, byte.MaxValue].Sample(static past =>
        {
            using var doc = PdfAXrefSectionsFuzzTests.Open(" leading text instead of an indirect object");
            doc.Objects.XrefState.Set(1, XrefEntryType.InFile, doc.Objects.Source.Length + past, 0);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            PdfAFileObjects.Check(scan);
            return scan.Context.FailureOf(PdfARule.IndirectObjectSpacing) is null && scan.Findings.Count == 0;
        });
}
