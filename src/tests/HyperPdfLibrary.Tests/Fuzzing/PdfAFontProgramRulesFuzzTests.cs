// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font embedding, encoding and character map findings from generated font programs.</summary>
public sealed class PdfAFontProgramRulesFuzzTests
{
    /// <summary>A program with a Unicode cmap.</summary>
    private const string UnicodeMap = "unicode";

    /// <summary>A missing font program.</summary>
    private const string Missing = "missing";

    /// <summary>The Windows character map platform.</summary>
    private const int Windows = 3;

    /// <summary>The text rendering mode that draws nothing.</summary>
    private const int InvisibleMode = 3;

    /// <summary>A Unicode cmap permits a listed difference name, but cannot supply Unicode for an unlisted one.</summary>
    [Test]
    public void AUnicodeMapDoesNotDefineUnknownGlyphNames() =>
        Gen.OneOf("A", "space", "acute").Sample(static glyph =>
        {
            foreach (var listed in new[] { true, false })
            {
                var name = listed ? glyph : $"Unlisted{glyph}";
                using var doc = StructureDocuments.Open($"/Encoding << /BaseEncoding /WinAnsiEncoding /Differences [0 /{name}] >>");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                var program = new PdfAFontProgram(true, true) { TrueType = new(1, [], 0, [new(Windows, 1, 0)], []) };
                PdfAFontProgramRules.Check(context, new(doc.Catalog, PdfAFontKind.TrueType, null) { Program = program });
                if ((context.FailureOf(PdfARule.TrueTypeEncoding) is null) != listed)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Symbolic and ordinary fonts have different requirements for the platform and number of cmaps.</summary>
    [Test]
    public void CharacterMapRulesDistinguishSymbolicFonts() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (symbolic, symbol, unicode, roman) =>
        {
            List<PdfATrueTypeCmap> maps = [];
            if (symbol)
            {
                maps.Add(new(Windows, 0, 0));
            }

            if (unicode)
            {
                maps.Add(new(Windows, 1, 0));
            }

            if (roman)
            {
                maps.Add(new(1, 0, 0));
            }

            using var doc = StructureDocuments.Open(symbolic ? "/FontDescriptor << /Flags 4 >>" : string.Empty);
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA4, budget.Token);
            var font = new PdfAFontUse(doc.Catalog, PdfAFontKind.TrueType, null) { Program = new(true, true) { TrueType = new(1, [], 0, [.. maps], []) } };
            PdfAFontProgramRules.Check(context, font);
            return (context.FailureOf(PdfARule.TrueTypeSymbolicCmapPdfA4) is null) == (!symbolic || symbol || roman)
                && (context.FailureOf(PdfARule.TrueTypeSymbolicCmapPdfA1) is null) == (!symbolic || maps.Count == 1)
                && (context.FailureOf(PdfARule.TrueTypeSymbolicCmap) is null) == (!symbolic || maps.Count == 1 || symbol)
                && (context.FailureOf(PdfARule.TrueTypeCmap) is null) == (symbolic || unicode || roman)
                && (context.FailureOf(PdfARule.TrueTypeCmapPdfA4) is null) == (symbolic || unicode || roman);
        });

    /// <summary>A difference name needs a Unicode cmap and a listed glyph. Missing programs leave that test to the separate embedding rule.</summary>
    [Test]
    public void DifferencesAreCheckedAgainstTheEmbeddedProgram() =>
        Gen.Select(Gen.OneOf(Missing, "broken", "plain", "otherProgram", UnicodeMap), Gen.OneOf("/A", "/UnlistedGlyph", "false"), Gen.Bool).Sample(
            static (kind, name, malformed) =>
            {
                var diff = malformed ? "false" : $"[1 {name}]";
                using var doc = StructureDocuments.Open($"/Encoding << /BaseEncoding /WinAnsiEncoding /Differences {diff} >>");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                PdfATrueTypeCmap[] maps = kind == UnicodeMap ? [new(Windows, 1, 0)] : [];
                var program = new PdfAFontProgram(kind != Missing, kind is not (Missing or "broken")) { TrueType = kind == "otherProgram" ? null : new(1, [], 0, maps, []) };
                PdfAFontProgramRules.Check(context, new(doc.Catalog, PdfAFontKind.TrueType, null) { Program = program, Modes = 1 });
                return (context.FailureOf(PdfARule.TrueTypeEncoding) is null) == (kind == Missing || (kind == UnicodeMap && (malformed || name != "/UnlistedGlyph")))
                    && (context.FailureOf(PdfARule.FontEmbedded) is null) == program.IsEmbedded;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Only an embedded CIDFontType2 needs a CIDToGIDMap. Invisible text alone does not require an embedded font.</summary>
    [Test]
    public void CidEmbeddingAndMappingAreSeparateRequirements() =>
        Gen.Select(Gen.OneOf("Type3", "Type0", "CIDFontType2", "CIDFontType0", string.Empty), Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (subtype, map, embedded, visible) =>
            {
                var descendant = subtype.Length == 0 ? "[]" : $"[<< /Subtype /{subtype} {(map ? "/CIDToGIDMap /Identity" : string.Empty)} >>]";
                using var doc = StructureDocuments.Open($"/DescendantFonts {descendant}");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                var font = new PdfAFontUse(doc.Catalog, PdfAFontKind.Type0, null) { Program = new(embedded, embedded), Modes = visible ? 1 : 1 << InvisibleMode };
                PdfAFontProgramRules.Check(context, font);
                return (context.FailureOf(PdfARule.CidFontToGidMap) is not null) == (embedded && !map && subtype == "CIDFontType2")
                    && (context.FailureOf(PdfARule.FontEmbedded) is not null) == (!embedded && visible && subtype.StartsWith("CIDFont", StringComparison.Ordinal));
            },
            iter: FuzzInputs.CombinedCases);
}
