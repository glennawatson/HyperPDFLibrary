// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the dictionary and bytecode halves of composite font character maps.</summary>
public sealed class PdfACompositeFontRulesFuzzTests
{
    /// <summary>The horizontal identity encoding.</summary>
    private const string HorizontalIdentity = "/Identity-H";

    /// <summary>A map with an unavailable source.</summary>
    private const string Closed = "closed";

    /// <summary>Identity names, embedded maps, and missing or damaged maps give distinct results for validation, glyph splitting and text extraction.</summary>
    [Test]
    public void NamedAndEmbeddedMapsKeepTheirSeparateRoles() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("null", HorizontalIdentity, "/Identity-V", "/Other", "0", "4 0 R")),
            Gen.Const(shape.Pick("plain", Closed, "invalid", "horizontal", "external")),
            Gen.Const(shape.Pick(string.Empty, "/CMapName /Identity-H", "/CMapName /Other", "/CMapName (Other)")),
            Gen.Const(shape.Flag()))).Sample(
                static (encoding, content, entry, descendant) =>
                {
                    var program = content switch { "invalid" => "1 begincidchar <01> -1 endcidchar", "horizontal" => "/Identity-H usecmap", "external" => "/Other usecmap", _ => string.Empty };
                    using var doc = StructureDocuments.Open(
                        $"/Subtype /Type0 /Encoding {encoding} {(descendant ? "/DescendantFonts [<< /Subtype /CIDFontType2 /CIDToGIDMap 4 0 R >>]" : string.Empty)}",
                        MiniPdf.Stream(entry, program));
                    var embedded = encoding == "4 0 R";
                    if (embedded && content == Closed)
                    {
                        doc.Catalog.Set(KnownName.Encoding, PdfValue.FromStream(PdfAFontStreamsFuzzTests.ClosedStream(0)));
                    }

                    using var budget = FuzzInputs.Budget();
                    var context = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
                    var state = new PdfATextWalkState(context);
                    var use = PdfAFontLookup.FromValue(state, PdfValue.FromDictionary(doc.Catalog))!;
                    use.Modes = 1;
                    PdfACompositeFontRules.Check(context, use);
                    var identity = encoding is HorizontalIdentity or "/Identity-V";
                    var expectedCodes = identity || (embedded && content is "plain" or "horizontal");
                    var text = PdfAToUnicode.Read(doc.Objects, doc.Catalog.Get(KnownName.Encoding), budget.Token);
                    return (context.FailureOf(PdfARule.CMapNamePdfA1) is null) == (embedded || identity || encoding == "null")
                        && (use.Codes is not null) == expectedCodes && (text.Text('A') == "A") == (identity || (embedded && content != Closed && entry == "/CMapName /Identity-H"));
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>An unreadable embedded map supplies neither a writing mode to compare nor any Unicode mappings.</summary>
    [Test]
    public void UnreadableMapDoesNotSupplyAWritingModeOrText() =>
        Gen.Byte.Sample(static code =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var stream = PdfAFontStreamsFuzzTests.ClosedStream(code);
            stream.Dictionary.Set(KnownName.WMode, PdfValue.FromInteger(1));
            var encoding = PdfValue.FromStream(stream);
            doc.Catalog.Set(KnownName.Encoding, encoding);
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            PdfACompositeFontRules.Check(context, new(doc.Catalog, PdfAFontKind.Type0, null));
            return context.FailureOf(PdfARule.CMapWModeMatchesDictionary) is null && PdfAToUnicode.Read(doc.Objects, encoding, budget.Token) == PdfAToUnicode.None;
        });

    /// <summary>A mismatch between an embedded CMap and its font is independent of an unknown base CMap or a missing glyph map.</summary>
    [Test]
    public void EmbeddedCMapsCompareCollectionsModesAndIdentifiers() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick("null", HorizontalIdentity, "/Unknown")),
            Gen.Const(shape.Flag()))).Sample(static (same, large, vertical, parent, glyphMap) =>
        {
            var descriptor = $"/CIDSystemInfo << /Registry (Adobe) /Ordering ({(same ? "Japan1" : "GB1")}) /Supplement 1 >>";
            var program = $"/WMode {(vertical ? 1 : 0)} def 1 begincidchar <01> {(large ? "65536" : "1")} endcidchar";
            using var doc = StructureDocuments.Open(
                $"/Encoding 4 0 R /DescendantFonts [<< /Subtype /CIDFontType2 {descriptor} {(glyphMap ? "/CIDToGIDMap /Identity" : string.Empty)} >>]",
                MiniPdf.Stream($"/UseCMap {parent} /CMapName (Embedded) /WMode 0 /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 0 >>", program));
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            PdfACompositeFontRules.Check(context, new(doc.Catalog, PdfAFontKind.Type0, null) { Modes = 1 });
            return (context.FailureOf(PdfARule.Type0CMapOrderingPdfA1) is null) == same && context.FailureOf(PdfARule.Type0CMapOrdering) is not null
                && (context.FailureOf(PdfARule.CMapWModeMatchesDictionary) is not null) == vertical && (context.FailureOf(PdfARule.CMapMaximumCid) is not null) == large
                && (context.FailureOf(PdfARule.CMapReferencedName) is not null) == (parent == "/Unknown") && (context.FailureOf(PdfARule.CidFontToGidMapPdfA1) is null) == glyphMap;
        });
}
