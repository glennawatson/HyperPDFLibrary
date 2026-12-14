// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the different glyph-list requirements for PDF/A-1 and later editions.</summary>
public sealed class PdfAFontSubsetRulesFuzzTests
{
    /// <summary>The number of CIDs represented by one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The maximum CIDSet prefix used for PDF/A validation.</summary>
    private const int CidSetLimit = 16_384;

    /// <summary>The program has a default glyph and one encoded glyph.</summary>
    private const int GlyphCount = 2;

    /// <summary>The optional default glyph cannot stand in for another glyph when the numbers of entries agree.</summary>
    [Test]
    public void OptionalDefaultGlyphCannotReplaceAMissingName() =>
        Gen.OneOf("A", "B", "acute").Sample(static name =>
        {
            const string space = "space";
            HashSet<string> program = [PdfAEncodingTables.Notdef, space, name];
            return PdfAFontSubsetRules.ListsAll([space, name], program)
                && !PdfAFontSubsetRules.ListsAll([space, PdfAEncodingTables.Notdef], program)
                && !PdfAFontSubsetRules.ListsAll([space, "other"], program);
        });

    /// <summary>Character sets identify glyphs by their PDF names. Part 1 asks about shown glyphs, but part 2 asks about every glyph in the embedded font.</summary>
    [Test]
    public void CharacterSetsCompareAgainstTheRightGlyphs()
    {
        _ = Type1Program.TryParse(TestFontPrograms.Type1(out var clear), clear, out var type1);
        _ = CffProgram.TryParse(TestFontPrograms.Cff(), out var cff);
        var names = Gen.OneOf(string.Empty, "/A", "/B", "/A/B", "/A/B/.notdef", "/.notdef/A", "/A/Other");
        FuzzShapes.Cycle(shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), names)).Sample(
            (first, compact, embedded, listed) =>
            {
                using var doc = StructureDocuments.Open($"/BaseFont /ABCDEF+Test /FontDescriptor << {(listed.Length == 0 ? string.Empty : $"/CharSet (0 {listed})")} >>");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, first ? PdfALevel.PdfA1B : PdfALevel.PdfA2B, budget.Token);
                var use = new PdfAFontUse(doc.Catalog, PdfAFontKind.Type1, null);
                use.Glyphs.Add(0, PdfAGlyphUse.Rendered);
                use.Glyphs.Add(1, PdfAGlyphUse.Rendered);
                use.Glyphs.Add(-1, PdfAGlyphUse.Rendered);
                var program = new PdfAFontProgram(embedded, embedded) { Type1 = compact ? null : type1, Cff = compact ? cff : null };
                var font = new PdfAGlyphFont(use, program, doc.Objects) { Encoding = new(["A", "missing"], null) };
                PdfAFontSubsetRules.CheckCharSet(context, font);
                var failed = context.FailureOf(first ? PdfARule.CharSetCompletePdfA1 : PdfARule.CharSetComplete) is not null;
                return failed == (first ? !embedded || !listed.Contains("/A", StringComparison.Ordinal) : embedded && listed.Length != 0 && listed is not ("/A/B" or "/A/B/.notdef"));
            },
            iter: FuzzInputs.CombinedCases);
    }

    /// <summary>A subset name triggers a character or CID inventory even when the entire descriptor is missing.</summary>
    [Test]
    public void MissingDescriptorCannotDescribeASubset() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (cid, subset) =>
        {
            var name = subset ? "ABCDEF+Short" : "Short";
            using var doc = StructureDocuments.Open(cid ? $"/DescendantFonts [<< /BaseFont /{name} >>]" : $"/BaseFont /{name}");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
            PdfAFontSubsetRules.Check(context, new(doc.Catalog, cid ? PdfAFontKind.Type0 : PdfAFontKind.Type1, null));
            return (context.FailureOf(cid ? PdfARule.CidSetCompletePdfA1 : PdfARule.CharSetCompletePdfA1) is not null) == subset;
        });

    /// <summary>CID bits are big-endian within each byte. A missing bit or a CID outside the array cannot select a glyph.</summary>
    [Test]
    public void CidsSelectOnlyExistingBits() =>
        Gen.Select(Gen.Byte.Array[0, ByteBits], Gen.Int[-ByteBits, ByteBits * ByteBits]).Sample(static (bits, cid) =>
        {
            var expected = cid >= 0 && cid < bits.Length * ByteBits && ((bits[cid / ByteBits] >> (ByteBits - 1 - (cid % ByteBits))) & 1) == 1;
            return PdfAFontSubsetRules.IsSet(bits, cid) == expected;
        });

    /// <summary>Part 1 requires a CIDSet in an embedded subset; later parts check completeness only when the set and program are present.</summary>
    [Test]
    public void CidSetsDistinguishShownGlyphsFromTheWholeProgram() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (first, embedded, hasSet, hasMapping, includesGlyph) =>
            {
                using var doc = StructureDocuments.Open("/DescendantFonts [<< /BaseFont /ABCDEF+Subset /FontDescriptor << >> >>]");
                using var budget = FuzzInputs.Budget();
                var use = new PdfAFontUse(doc.Catalog, PdfAFontKind.Type0, hasMapping ? PdfACidCodes.IdentityCodes : null);
                use.Glyphs.Add(0, PdfAGlyphUse.Rendered);
                use.Glyphs.Add(1, PdfAGlyphUse.Rendered);
                use.Glyphs.Add(GlyphCount, PdfAGlyphUse.Rendered);
                var program = new PdfAFontProgram(embedded, embedded) { TrueType = new(1, [0, 1], GlyphCount, null, []) };
                var font = new PdfAGlyphFont(use, program, doc.Objects) { Codes = use.Codes };
                if (hasSet)
                {
                    byte[] bits = [includesGlyph ? (byte)0x40 : (byte)0];
                    font.Descriptor!.Set(KnownName.CIDSet, PdfValue.FromStream(new(new(doc.Objects), bits)));
                }

                var context = new PdfAValidationContext(doc, first ? PdfALevel.PdfA1B : PdfALevel.PdfA2B, budget.Token);
                PdfAFontSubsetRules.CheckCidSet(context, font);
                var failed = context.FailureOf(first ? PdfARule.CidSetCompletePdfA1 : PdfARule.CidSetComplete) is not null;
                var checkedProgram = new PdfAFontProgram(true, true) { TrueType = program.TrueType };
                var shownFont = new PdfAGlyphFont(use, checkedProgram, doc.Objects) { Codes = PdfACidCodes.IdentityCodes };
                var missing = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
                shownFont.Descriptor!.Set(KnownName.CIDSet, PdfValue.FromStream(new(new(doc.Objects), [0])));
                PdfAFontSubsetRules.CheckCidSet(missing, shownFont);
                return missing.FailureOf(PdfARule.CidSetCompletePdfA1) is not null
                    && failed == (first ? !embedded || !hasSet || (hasMapping && !includesGlyph) : embedded && hasSet && !includesGlyph);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>A subset tag has exactly six ASCII capitals before a plus sign.</summary>
    [Test]
    public void OnlyTaggedFontsAreSubsets() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick(string.Empty, "ABC", "ABCDEFG", "ABCDEF+", "ABCDEF+Font", "ABcDEF+Font"))).Sample(static name =>
        {
            using var doc = StructureDocuments.Open(name.Length == 0 ? string.Empty : $"/BaseFont /{name}");
            return PdfAFontSubsetRules.IsSubset(doc.Objects, doc.Catalog) == name.StartsWith("ABCDEF+", StringComparison.Ordinal);
        });

    /// <summary>The CIDSet read limit truncates the decoded byte array, not its first or last set bit.</summary>
    [Test]
    public void CidSetReadsOnlyTheDefinedPrefix() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Pick(0, CidSetLimit - 1, CidSetLimit, CidSetLimit + 1)), Gen.Byte)).Sample(static (length, value) =>
        {
            var bytes = new byte[length];
            bytes.AsSpan().Fill(value);
            var stream = new PdfStream(new(null), bytes);
            using var budget = FuzzInputs.Budget();
            return PdfAFontSubsetRules.ReadBits(stream, budget.Token).AsSpan().SequenceEqual(bytes.AsSpan(0, Math.Min(length, CidSetLimit)));
        });
}
