// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font dictionary requirements independently of glyph and program parsing.</summary>
public sealed class PdfAFontDictionaryRulesFuzzTests
{
    /// <summary>Of the named encodings, only MacRoman and WinAnsi are standard for a non-symbolic TrueType font.</summary>
    [Test]
    public void NonSymbolicFontsNeedAStandardEncoding() =>
        Gen.OneOf("MacRomanEncoding", "WinAnsiEncoding", "MacExpertEncoding").Sample(static name =>
        {
            using var doc = StructureDocuments.Open($"/Encoding /{name}");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
            PdfAFontDictionaryRules.Check(context, new(doc.Catalog, PdfAFontKind.TrueType, null));
            return (context.FailureOf(PdfARule.TrueTypeEncodingPdfA1) is null) == (name != "MacExpertEncoding");
        });

    /// <summary>Program subtype, width array size and encoding differences are separate rules.</summary>
    [Test]
    public void EmbeddedFontSubtypesDependOnThePdfAPart() =>
        Gen.Select(Gen.OneOf("Type1C", "CIDFontType0C", "OpenType", "other", "null"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (type, symbolic, differences, widths) =>
        {
            var encoding = differences ? "<< /BaseEncoding /WinAnsiEncoding /Differences [1 /A] >>" : "/WinAnsiEncoding";
            using var doc = StructureDocuments.Open(
                $"/FontDescriptor << /FontFile3 4 0 R /Flags {(symbolic ? "4" : "32")} >> /Encoding {encoding} {(widths ? "/Widths [1]" : string.Empty)}",
                MiniPdf.Stream(type == "null" ? string.Empty : $"/Subtype /{type}", string.Empty));
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            PdfAFontDictionaryRules.Check(context, new(doc.Catalog, PdfAFontKind.TrueType, null));
            return (context.FailureOf(PdfARule.FontFileSubtypePdfA1) is null) == (type is "null" or "Type1C" or "CIDFontType0C")
                && (context.FailureOf(PdfARule.FontFileSubtype) is null) == (type != "other")
                && (context.FailureOf(PdfARule.SimpleFontWidths) is null) == widths
                && (context.FailureOf(PdfARule.TrueTypeEncodingPdfA1) is null) == (symbolic || !differences);
        });

    /// <summary>A descendant subtype must be a recognized font subtype, not an arbitrary PDF name.</summary>
    [Test]
    public void DescendantSubtypesAreChecked() =>
        Gen.OneOf("Type1", "MMType1", "TrueType", "Type3", "Type0", "CIDFontType0", "CIDFontType2", "Other").Sample(static name =>
        {
            using var doc = StructureDocuments.Open($"/DescendantFonts [<< /Subtype /{name} >>]");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            PdfAFontDictionaryRules.Check(context, new(doc.Catalog, PdfAFontKind.Type0, null));
            return (context.FailureOf(PdfARule.FontSubtype) is not null) == (name == "Other");
        });
}
