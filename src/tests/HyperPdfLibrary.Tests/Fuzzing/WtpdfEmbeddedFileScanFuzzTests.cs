// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks independent description and declaration requirements for named files.</summary>
public sealed class WtpdfEmbeddedFileScanFuzzTests
{
    /// <summary>Metadata with an accessibility declaration.</summary>
    private const string Declared = "declared";

    /// <summary>An XMP packet containing one accessibility declaration.</summary>
    private const string Declaration = """
        <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description xmlns:pdfd="http://pdfa.org/declarations/"><pdfd:declarations><rdf:Bag><rdf:li rdf:parseType="Resource">
        <pdfd:conformsTo>https://www.w3.org/TR/WCAG22/</pdfd:conformsTo></rdf:li></rdf:Bag></pdfd:declarations></rdf:Description></rdf:RDF></x:xmpmeta>
        """;

    /// <summary>A description applies to every attachment, while only non-PDF file streams need a declaration.</summary>
    [Test]
    public void DescriptionAndDeclarationHaveDifferentScopes() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf("missing", "empty", Declared)).Sample(static (pdf, described, streamed, metadata) =>
        {
            var name = pdf ? "note.PdF" : "note.txt";
            using var doc = StructureDocuments.Open(
                $"/Names << /EmbeddedFiles << /Names [({name}) 4 0 R] >> >>",
                $"<< /Type /Filespec /F ({name}) {(described ? "/Desc (file)" : string.Empty)} {(streamed ? "/EF << /F 5 0 R >>" : string.Empty)} >>",
                MiniPdf.Stream(metadata == "missing" ? string.Empty : "/Metadata 6 0 R", "content"),
                MiniPdf.Stream("/Type /Metadata /Subtype /XML", metadata == Declared ? Declaration : "<x/>"));
            using var budget = FuzzInputs.Budget();
            List<PdfWtpdfFinding> findings = [];
            WtpdfEmbeddedFileScan.Run(doc, findings, budget.Token);
            return findings.Exists(static finding => finding.Clause == "8.14.1") != described
                && findings.Exists(static finding => finding.Clause == "7.2.2") == (streamed && !pdf && metadata != Declared);
        });
}
