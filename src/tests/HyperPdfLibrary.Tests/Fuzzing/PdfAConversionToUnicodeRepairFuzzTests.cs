// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the text retained when a font's ToUnicode map contains a range crossing byte boundaries.</summary>
public sealed class PdfAConversionToUnicodeRepairFuzzTests
{
    /// <summary>An encoding with unknown code widths.</summary>
    private const string ForeignEncoding = "/Other";

    /// <summary>Each composite map covers all 65,536 codes.</summary>
    private const int CompositeSamples = 16;

    /// <summary>A repaired font keeps the mapped text and refers to a separate map object. Running the repair again must not change it.</summary>
    [Test]
    public void SimpleFontRepairRetainsMappedCharacters() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick("/Type1", "/MMType1", "/TrueType", "/Type3")))).Sample(static (direct, crossing, subtype) =>
        {
            const int fontNumber = 4;
            var cmap = $"1 beginbfchar <41> <03A9> endbfchar 1 beginbfrange <00FF> <{(crossing ? "0100" : "00FF")}> <0042> endbfrange";
            using var doc = StructureDocuments.Open("/Font 4 0 R", $"<< /Subtype {subtype} /BaseFont /Helvetica /ToUnicode 5 0 R >>", MiniPdf.Stream(string.Empty, cmap));
            var font = StructureDocuments.Dictionary(doc, fontNumber);
            if (direct)
            {
                font.Set(KnownName.ToUnicode, font.Get(KnownName.ToUnicode));
            }

            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            PdfAConversionToUnicodeRepair.Apply(session);
            var result = StructureDocuments.Dictionary(doc, fontNumber);
            var text = PdfAToUnicode.Read(doc.Objects, result.Get(KnownName.ToUnicode), budget.Token);
            PdfAConversionToUnicodeRepair.Apply(session);
            return text.Text('A') == "Ω" && session.GetChanges().Length == (crossing ? 1 : 0) && result.GetRaw(KnownName.ToUnicode).IsReference == (!direct || crossing);
        });

    /// <summary>Identity composite fonts have two-byte source codes. Other encodings and fonts missing their descendants cannot be rebuilt.</summary>
    [Test]
    public void CompositeMapsRequireAKnownWidthAndDescendant() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("/Identity-H", "/Identity-V", ForeignEncoding)),
            Gen.Const(shape.Flag()))).Sample(
            static (encoding, descendant) =>
        {
            const string program = "1 beginbfrange <00FF> <0100> <0042> endbfrange 1 beginbfchar <0041> <03A9> endbfchar";
            using var doc = StructureDocuments.Open(
                $"/Subtype /Type0 /Encoding {encoding} /ToUnicode 4 0 R {(descendant ? "/DescendantFonts [<< /Subtype /CIDFontType2 >>]" : string.Empty)}",
                MiniPdf.Stream(string.Empty, program));
            using var budget = FuzzInputs.Budget();
            var existing = PdfAToUnicode.Read(doc.Objects, doc.Catalog.Get(KnownName.ToUnicode), budget.Token);
            var bytes = PdfAConversionToUnicodeRepair.Build(doc.Catalog, existing);
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            PdfAConversionToUnicodeRepair.Apply(session);
            return bytes is null
                ? !descendant || encoding == ForeignEncoding
                : descendant && encoding != ForeignEncoding && PdfAToUnicode.Read(doc.Objects, PdfValue.FromStream(new(new(doc.Objects), bytes)), budget.Token).Text('A') == "Ω"
                    && session.GetChanges().Length == 1;
        },
            iter: CompositeSamples);
}
