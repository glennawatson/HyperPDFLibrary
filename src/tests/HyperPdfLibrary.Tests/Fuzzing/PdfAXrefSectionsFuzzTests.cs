// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the PDF/A reading of cross-reference sections independently of document-opening repairs.</summary>
public sealed class PdfAXrefSectionsFuzzTests
{
    /// <summary>The final keyword still denotes a table when nothing follows it, but its line end is missing.</summary>
    [Test]
    public void BareTableKeywordHasNoLineEnd() =>
        Gen.OneOf("xref", "xref\r", "xref\n").Sample(static table =>
        {
            using var doc = Open($"startxref 13\n{table}");
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var layout = PdfAXrefSections.Read(scan);
            return layout.Sections.Count == 1 && !layout.LineEnds;
        });

    /// <summary>A final subsection number without a count has no separator even when the table keyword has a valid line end.</summary>
    [Test]
    public void UnfinishedSubsectionHasNoSpaceAfterTheNumber() =>
        Gen.Byte.Sample(static number =>
        {
            using var doc = Open(string.Create(CultureInfo.InvariantCulture, $"startxref 13\nxref\n{number}"));
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var layout = PdfAXrefSections.Read(scan);
            return layout.Sections.Count == 1 && layout.LineEnds && !layout.SubsectionSpacing;
        });

    /// <summary>Missing, nonnumeric and out-of-file startxref values have no sections. The reference reader retries one byte before the given address.</summary>
    [Test]
    public void StartReferencesAreInRangeAndMayBeOneByteLate() =>
        Gen.OneOf("absent", "wrong", "negative", "past", "plain", "late", "far").Sample(static kind =>
        {
            var next = kind switch
            {
                "absent" => string.Empty,
                "wrong" => "startxref q",
                "negative" => "startxref -1",
                "past" => "startxref 999",
                "late" => "startxref 1",
                "far" => "startxref 2",
                _ => "startxref 0",
            };
            using var doc = Open($"xref\n0 0\ntrailer\n<< >>\n{next}");
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var layout = PdfAXrefSections.Read(scan);
            return layout.Sections.Count == (kind is "plain" or "late" ? 1 : 0) && layout.First?.Offset == layout.Last?.Offset;
        });

    /// <summary>Spacing is checked on the raw table bytes, including a truncated header or subsection. Trailer findings count only after a complete dictionary.</summary>
    [Test]
    public void TableSpacingAndTrailerLimitsAreIndependent() =>
        Gen.Select(Gen.OneOf(string.Empty, "\r", "\n", "\r\n", " ", "\rX"), Gen.OneOf(string.Empty, "0", "0 ", "0 x", "0 0", "0\t0"), Gen.OneOf(string.Empty, "null", "<< /A <x> >>", "<< /A <x> >"))
            .Sample(
                static (line, range, trailer) =>
                {
                    const string prefix = "startxref ";
                    var text = string.Create(CultureInfo.InvariantCulture, $"{prefix}{prefix.Length + 1 + 1 + 1}\nxref{line}{range}{(trailer.Length != 0 ? $"\ntrailer\n{trailer}" : string.Empty)}");
                    using var doc = Open(text);
                    using var budget = FuzzInputs.Budget();
                    using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
                    var layout = PdfAXrefSections.Read(scan);
                    PdfAXrefSections.CheckMainTrailer(scan, layout);
                    return line.Length == 0 && range.Length != 0
                        ? layout.Sections.Count == 0
                        : layout.Sections.Count == 1 && layout.LineEnds == (line is "\r" or "\n" or "\r\n" && range.Length > 0)
                        && (scan.Context.FailureOf(PdfARule.HexStringCharacters) is not null) == trailer.EndsWith(">>", StringComparison.Ordinal);
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>A hybrid table follows its xref stream first, then its previous table.</summary>
    [Test]
    public void OlderTablesAndHybridStreamsAreNotInterchanged() =>
        Gen.Bool.Sample(static hybrid =>
        {
            const string old = "xref\n0 0\ntrailer << >>\n";
            const string stream = "8 0 obj\n<< /Size 0 >>\nendobj\n";
            var link = hybrid ? string.Create(CultureInfo.InvariantCulture, $"/XRefStm {old.Length}") : string.Empty;
            var data = string.Create(CultureInfo.InvariantCulture, $"{old}{stream}xref\n0 0\ntrailer << /Prev 0 {link} >>\nstartxref {old.Length + stream.Length}");
            using var doc = Open(data);
            using var budget = FuzzInputs.Budget();
            using var scan = new PdfAFileScan(new(doc, PdfALevel.PdfA2B, budget.Token));
            var layout = PdfAXrefSections.Read(scan);
            return layout.HasStream == hybrid && layout.First?.Offset == 0 && layout.Last?.Offset == old.Length + stream.Length && layout.Sections.Count == 1 + 1 + (hybrid ? 1 : 0);
        });

    /// <summary>Creates a document whose raw bytes are exactly the section being checked, with no opening repair.</summary>
    /// <param name="raw">The file bytes as ASCII.</param>
    /// <returns>The document owning the file.</returns>
    internal static PdfDocument Open(string raw)
    {
        var store = new PdfObjectStore(new MemoryPdfByteSource(Encoding.ASCII.GetBytes(raw)), true, new() { Trailer = new(null) });
        store.Catalog = new(store);
        store.Catalog.Set(KnownName.Pages, PdfValue.FromDictionary(new(store)));
        return PdfDocumentReader.Create(store, null);
    }
}
