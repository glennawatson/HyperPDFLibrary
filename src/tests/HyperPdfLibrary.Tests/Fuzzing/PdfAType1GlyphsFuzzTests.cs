// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Type 1 and compact font glyph selection with and without a name in the PDF encoding.</summary>
public sealed class PdfAType1GlyphsFuzzTests
{
    /// <summary>When the PDF does not name a glyph, a code outside a Type 1 font's built-in encoding cannot select one.</summary>
    [Test]
    public void AnUnencodedTypeOneGlyphIsAbsent() =>
        Gen.OneOf(-1, (int)'Z', int.MaxValue).Sample(static code =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var parsed = Type1Program.TryParse(TestFontPrograms.Type1(out _), out var type1);
            var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type1, null), new(true, parsed) { Type1 = type1 }, doc.Objects);
            var mapped = PdfAType1Glyphs.Facts(font, 'A');
            var absent = PdfAType1Glyphs.Facts(font, code);
            return parsed && absent.Present is false && mapped.Present is true && mapped.ProgramWidth is TestFontPrograms.WidthA;
        });

    /// <summary>A compact font with no PDF encoding uses its own glyph advance, falling back to the default glyph for an unmapped code.</summary>
    [Test]
    public void BuiltInCompactEncodingSelectsBothWidths() =>
        Gen.OneOf((int)'A', (int)'B').Sample(static code =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            if (!CffProgram.TryParse(TestFontPrograms.Cff(), out var program))
            {
                return false;
            }

            var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type1, null), new(true, true) { Cff = program }, doc.Objects);
            var width = code == 'A' ? TestFontPrograms.WidthA : TestFontPrograms.WidthB;
            return PdfAType1Glyphs.Facts(font, code).ProgramWidth.Equals((double)width) && PdfAType1Glyphs.Facts(font, int.MaxValue).ProgramWidth is 0;
        });

    /// <summary>Default widths are already text units. Other font matrices scale an advance without rounding it first.</summary>
    [Test]
    public void HorizontalScaleIsAppliedBeforeRounding() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (width, normal) =>
        {
            const int units = 1000;
            const float half = 0.5F;
            var scale = normal ? FontMatrix.Default : FontMatrix.FromScale(half);
            var advance = width + half;
            var expected = normal ? advance : advance * (units * half);
            return Math.Abs(PdfAType1Glyphs.ScaleWidth(scale, advance) - expected) < double.Epsilon;
        });

    /// <summary>A program with no simple outlines cannot supply a glyph width or name.</summary>
    [Test]
    public void UnavailableSimpleOutlinesFallBackToTheDescriptor() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Pick(1, (int)'A')))).Sample(
            static (named, available, code) =>
            {
                using var doc = StructureDocuments.Open("/FontDescriptor << /MissingWidth 1 >>");
                var program = new PdfAFontProgram(available, available);
                var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type1, null), program, doc.Objects) { Encoding = new([], named ? new() { [code] = "A" } : null) };
                var name = named ? "A" : null;
                var expected = available ? new PdfAGlyphFacts(name, false, 1, 1) : new PdfAGlyphFacts(name, null, null, null);
                return PdfAType1Glyphs.Facts(font, code) == expected && PdfAGlyphUnicode.Text(font, code, PdfAClaim.Part2) == name;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Both test programs contain A and B. A PDF encoding difference can select the other glyph, even for code zero.</summary>
    [Test]
    public void ProgramWidthsFollowGlyphNamesBeforeBuiltInCodes() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("Type1", "CFF", "missing")),
            Gen.Const(shape.Pick(0, (int)'A', (int)'B')),
            Gen.Const(shape.Pick(null, "A", "B", PdfAEncodingTables.Notdef, "absent")),
            Gen.Const(shape.Flag())))
            .Sample(
                static (kind, code, name, missingWidth) =>
                {
                    using var doc = StructureDocuments.Open(missingWidth ? "/FontDescriptor << /MissingWidth 1 >>" : string.Empty);
                    var type1 = kind == "Type1";
                    var program = PdfAFontProgram.Missing;
                    if (type1)
                    {
                        _ = Type1Program.TryParse(TestFontPrograms.Type1(out _), out var parsed);
                        program = new(true, true) { Type1 = parsed };
                    }
                    else if (kind == "CFF")
                    {
                        _ = CffProgram.TryParse(TestFontPrograms.Cff(), out var parsed);
                        program = new(true, true) { Cff = parsed };
                    }

                    var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type1, null), program, doc.Objects) { Encoding = new([], name is null ? null : new() { [code] = name }) };
                    var facts = PdfAType1Glyphs.Facts(font, code);
                    if (!program.IsEmbedded)
                    {
                        return facts == new PdfAGlyphFacts(name, null, null, null);
                    }

                    var glyph = name ?? ((char)code).ToString();
                    var present = code == 0 || glyph is "A" or "B" || (!type1 && glyph == PdfAEncodingTables.Notdef);
                    var width = glyph switch
                    {
                        "A" => TestFontPrograms.WidthA,
                        "B" => TestFontPrograms.WidthB,
                        "absent" when type1 && missingWidth => 1,
                        "\0" when type1 && missingWidth => 1,
                        _ => 0,
                    };
                    return facts == new PdfAGlyphFacts(name, present, width, missingWidth ? 1 : 0);
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>With no declared widths the standard font's named advance is used, or its missing-glyph width when the name is absent.</summary>
    [Test]
    public void StandardFontMetricsSupplyDictionaryFallback() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<StandardFont>())),
            Gen.Const(shape.Pick(null, "A", "space", "absent")))).Sample(
            static (standard, glyph) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var metrics = StandardFonts.Get(standard);
                var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type1, null), PdfAFontProgram.Missing, doc.Objects) { Metrics = metrics };
                float width = 0;
                if (glyph is null || !metrics.TryGetWidth(Encoding.Latin1.GetBytes(glyph), out width))
                {
                    _ = metrics.TryGetWidth(".notdef"u8, out width);
                }

                return PdfAType1Glyphs.MetricsWidth(font, glyph) is { } measured && Math.Abs(measured - width) < double.Epsilon;
            },
            iter: FuzzInputs.CombinedCases);
}
