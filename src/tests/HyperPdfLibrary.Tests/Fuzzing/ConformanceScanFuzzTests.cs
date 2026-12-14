// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which used resources the conformance report counts and how it describes them.</summary>
public sealed class ConformanceScanFuzzTests
{
    /// <summary>The number of names that fit in a font observation.</summary>
    private const int Listed = 8;

    /// <summary>A Type 3 font draws its own glyphs. A composite font's program belongs to the descendant, not the parent.</summary>
    [Test]
    public void FontEmbeddingFollowsTheSubtype() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("Type3", "Type0", "TrueType")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (type, descendants, embedded) =>
        {
            var descriptor = embedded ? "/FontDescriptor << /FontFile2 4 0 R >>" : string.Empty;
            var child = descendants ? $"/DescendantFonts [<< {descriptor} >>]" : string.Empty;
            using var doc = StructureDocuments.Open($"/Subtype /{type} {descriptor} {child}", MiniPdf.Stream(string.Empty, "font"));
            return ConformanceScan.IsNotEmbedded(doc.Catalog) == (type != "Type3" && (!embedded || (type == "Type0" && !descendants)));
        });

    /// <summary>Filter chains count LZW regardless of its position. Only a drawn device space without an output intent raises a missing-intent finding.</summary>
    [Test]
    public void ImageResourcesAndAttachedFilesCountIndependently() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("/DeviceGray", "/DeviceRGB", "/DeviceCMYK", "[/CalGray <<>>]")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (space, colourOp, intent, lzw, attached) =>
        {
            using var doc = StructureDocuments.OpenPage(
                attached ? "/AF [<< /Type /Filespec /F (note.txt) >>]" : string.Empty,
                "/Annots [<< /Subtype /Text >>] /Resources << /XObject << /Im 5 0 R /Fm 6 0 R >> >> /Contents 4 0 R",
                MiniPdf.Stream(string.Empty, colourOp ? "0 0 0 rg /Im Do /Fm Do" : "/Im Do /Fm Do"),
                MiniPdf.Stream($"/Subtype /Image /ColorSpace {space}", string.Empty),
                MiniPdf.Stream("/Subtype /Form /Group << /S /Transparency >>", "q Q"),
                MiniPdf.Stream(lzw ? "/Filter [/ASCIIHexDecode /LZWDecode]" : "/Filter [/ASCIIHexDecode]", string.Empty));
            using var budget = FuzzInputs.Budget();
            var observations = new ConformanceScan(doc).Run(null, intent, budget.Token);
            return Array.Exists(observations, static item => item.Kind == PdfConformanceFinding.LzwFilter) == lzw
                && Array.Exists(observations, static item => item.Kind == PdfConformanceFinding.EmbeddedFiles) == attached
                && Array.Exists(observations, static item => item.Kind == PdfConformanceFinding.MissingOutputIntent) == (!intent && (colourOp || space.StartsWith("/Device", StringComparison.Ordinal)))
                && Array.Exists(observations, static item => item.Kind == PdfConformanceFinding.Transparency && item.Count == 1);
        });

    /// <summary>Direct objects can be nested beyond the parser's limit by editing a document. Scripts beyond the scan's depth budget must not count.</summary>
    [Test]
    public void ScriptScanStopsAtItsNestingLimit() =>
        Gen.Bool.Sample(static deep =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var action = new PdfDictionary(doc.Objects);
            action.Set(KnownName.S, PdfValue.FromName(KnownName.JavaScript));
            var value = PdfValue.FromDictionary(action);
            var count = deep ? PdfLimits.MaxNesting : 1;
            for (var i = 0; i < count; i++)
            {
                value = PdfValue.FromArray(new(doc.Objects, [value]));
            }

            _ = StoreEditing.Add(doc.Objects, value);
            using var budget = FuzzInputs.Budget();
            var observations = new ConformanceScan(doc).Run(null, false, budget.Token);
            return Array.Exists(observations, static item => item.Kind == PdfConformanceFinding.JavaScript) != deep;
        });

    /// <summary>Each used unembedded font counts once, even when selected twice. Only the first eight names appear in the detail.</summary>
    [Test]
    public void FontObservationsListDistinctUsedFonts() =>
        Gen.Select(Gen.Int[0, Listed + 1], Gen.Bool).Sample(static (count, named) =>
        {
            var page = ConformancePdf.Page();
            var indexes = Enumerable.Range(1, count).ToArray();
            var names = Array.ConvertAll(indexes, index => named ? $"Font{index}" : "unnamed font");
            var resources = string.Join(' ', indexes.Select(index => $"/F{index} << /Type /Font /Subtype /Type1 {(named ? $"/BaseFont /{names[index - 1]}" : string.Empty)} >>"));
            page.Resources = $"/Font << {resources} >>";
            var runs = string.Join(' ', indexes.Select(static index => $"/F{index} 12 Tf (X) Tj"));
            page.Content = $"BT {runs} {runs} ET";
            using var doc = PdfDocumentReader.Open(page.ToBytes(), null);
            using var budget = FuzzInputs.Budget();
            var observations = new ConformanceScan(doc).Run(null, false, budget.Token);
            var observed = Array.Find(observations, static item => item.Kind == PdfConformanceFinding.NonEmbeddedFont);
            var detail = string.Join(", ", names.Take(Listed));
            if (count > Listed)
            {
                detail += string.Create(CultureInfo.InvariantCulture, $" and {count - Listed} more");
            }

            return observed.Count == count && observed.Detail == (count == 0 ? null : detail);
        });

    /// <summary>Graphics states, annotation opacity, and transparency groups each contribute to the transparency total.</summary>
    [Test]
    public void TransparencyCountsOnlyDrawnResourcesAndNormalAppearances() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("null", "/Normal", "[/Compatible]", "[/Multiply]", "/Screen")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(static (blend, soft, alpha, group, states) =>
            {
                var gs = $"/ExtGState << /G << /BM {blend} /SMask {(soft ? "<< >>" : "/None")} /CA {(alpha ? "0.5" : "1")} >> >>";
                var appearance = states ? "<< /On 5 0 R /Off false >>" : "5 0 R";
                using var doc = StructureDocuments.OpenPage(
                    string.Empty,
                    $"/Resources << {gs} >> /Contents 4 0 R /Annots [null << /Subtype /Square /CA 0.25 /AP << /N {appearance} >> >>]",
                    MiniPdf.Stream(string.Empty, "/G gs"),
                    MiniPdf.Stream(group ? "/Group << /S /Transparency >>" : string.Empty, string.Empty));
                using var budget = FuzzInputs.Budget();
                var observations = new ConformanceScan(doc).Run(null, false, budget.Token);
                var observed = Array.Find(observations, static item => item.Kind == PdfConformanceFinding.Transparency);
                var expected = 1 + (soft ? 1 : 0) + (alpha ? 1 : 0) + (group ? 1 : 0) + (blend is "[/Multiply]" or "/Screen" ? 1 : 0);
                return observed.Count == expected && !observed.ConflictsWithClaim;
            });
}
