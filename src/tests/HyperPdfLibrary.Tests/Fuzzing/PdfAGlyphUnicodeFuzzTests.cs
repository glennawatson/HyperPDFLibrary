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

/// <summary>Checks the precedence of explicit Unicode maps, Adobe collections and simple-font names.</summary>
public sealed class PdfAGlyphUnicodeFuzzTests
{
    /// <summary>A Type 1 PostScript program.</summary>
    private const string TypeOne = "Type1";

    /// <summary>A name-keyed compact font.</summary>
    private const string Compact = "CFF";

    /// <summary>Without an explicit ToUnicode map an ordinary simple font, even an unrecognised subtype, uses its named glyph.</summary>
    [Test]
    public void SimpleFallbackReadsTheEncodingName() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(PdfAFontKind.TrueType, (PdfAFontKind)(-1))),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (kind, early, named, embedded) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var program = embedded ? new PdfAFontProgram(true, true) { TrueType = new(1, [], 0, [], []) } : PdfAFontProgram.Missing;
                var font = new PdfAGlyphFont(new(doc.Catalog, kind, null), program, doc.Objects) { Encoding = new(named ? ["A"] : [], null) };
                return PdfAGlyphUnicode.Text(font, 0, early ? PdfAClaim.Part1 : PdfAClaim.Part2) == (named ? "A" : null);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Without ToUnicode only the standard Adobe collections give composite fonts the reference reader's mapped sentinel.</summary>
    [Test]
    public void CompositeCollectionsUseBothRegistryAndOrdering() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("Japan1", "CNS1", "GB1", "Korea1", "KR", "Other")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Byte)).Sample(
            static (ordering, adobe, identity, code) =>
            {
                using var doc = StructureDocuments.Open($"/DescendantFonts [<< /CIDSystemInfo << /Registry ({(adobe ? "Adobe" : "Custom")}) /Ordering ({ordering}) >> >>] /ToUnicode /Identity-H");
                using var budget = FuzzInputs.Budget();
                var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type0, null), PdfAFontProgram.Missing, doc.Objects)
                {
                    ToUnicode = identity ? PdfAToUnicode.Read(doc.Objects, doc.Catalog.Get(KnownName.ToUnicode), budget.Token) : PdfAToUnicode.None,
                };
                var fallback = adobe && ordering != "Other" ? " " : null;
                return PdfAGlyphUnicode.Text(font, code, PdfAClaim.Part1) == (identity ? ((char)code).ToString() : fallback);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Type 1 programs can supply a name when the PDF does not. An explicit difference wins over both built-in encodings.</summary>
    [Test]
    public void SimpleFontNamesFollowTheEditionAndProgram() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(TypeOne, Compact, "CID", "absent")),
            Gen.Const(shape.Pick(null, "B", "a1", "unknown")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (kind, name, legacy, mapped) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var code = mapped ? 'A' : 0;
                var program = PdfAFontProgram.Missing;
                if (kind == TypeOne)
                {
                    _ = Type1Program.TryParse(TestFontPrograms.Type1(out _), out var parsed);
                    program = new(true, true) { Type1 = parsed };
                }
                else if (kind != "absent")
                {
                    _ = CffProgram.TryParse(kind == "CID" ? TestFontPrograms.CidCff() : TestFontPrograms.Cff(), out var parsed);
                    program = new(true, true) { Cff = parsed };
                }

                var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type1, null), program, doc.Objects) { Encoding = new([], name is null ? null : new() { [code] = name }) };
                var builtIn = mapped && kind is TypeOne or Compact ? "A" : null;
                builtIn ??= !mapped && kind == Compact ? PdfAEncodingTables.Notdef : null;
                var text = (name ?? builtIn) switch
                {
                    "A" or "B" => legacy ? " " : name ?? builtIn,
                    PdfAEncodingTables.Notdef => legacy ? " " : "\0",
                    "a1" when !legacy => " ",
                    _ => null,
                };
                return PdfAGlyphUnicode.Text(font, code, legacy ? PdfAClaim.Part1 : PdfAClaim.Part2) == text;
            },
            iter: FuzzInputs.CombinedCases);
}
