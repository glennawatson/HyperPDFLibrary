// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph mapping and width lookup for symbolic and named TrueType fonts.</summary>
public sealed class PdfATrueTypeGlyphsFuzzTests
{
    /// <summary>A Macintosh Roman subtable.</summary>
    private const string Roman = "roman";

    /// <summary>A Windows Unicode subtable.</summary>
    private const string UnicodeMap = "unicode";

    /// <summary>A Windows symbol subtable.</summary>
    private const string SymbolMap = "symbol";

    /// <summary>A PostScript glyph name.</summary>
    private const string Post = "post";

    /// <summary>The glyph name used by all three mapping tables.</summary>
    private const string LetterA = "A";

    /// <summary>Windows character map platform identifier.</summary>
    private const int Windows = 3;

    /// <summary>Widths in this test are already expressed in text units.</summary>
    private const int Units = 1000;

    /// <summary>A font without PDF glyph names falls back to its program table, not to an unrelated glyph.</summary>
    [Test]
    public void ProgramNamesRespectTheCodeRange() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(-1, 0, 1)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (code, named, encoding, present, parsed) =>
        {
            var entries = encoding ? "/Encoding /StandardEncoding" : string.Empty;
            using var doc = StructureDocuments.Open($"{entries} /FirstChar 0 /LastChar 1 /Widths [false null]");
            var tables = new PdfATrueTypeTables(Units, [], 0, null, []);
            var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.TrueType, null), new(present, parsed) { TrueType = tables }, doc.Objects) { TrueTypeNames = named ? [LetterA] : null };
            var expected = encoding switch { false => " ", true when named && code == 0 => LetterA, _ => null };
            var facts = PdfATrueTypeGlyphs.Facts(font, code);
            var absent = code == 0 ? PdfAEncodingTables.Notdef : null;
            var name = present ? expected ?? PdfAEncodingTables.Notdef : absent;
            return PdfATrueTypeGlyphs.ProgramName(font, code) == expected && facts.Name == name
                && facts == (present && parsed ? new PdfAGlyphFacts(name, code == 0, 0, 0) : new PdfAGlyphFacts(name, null, null, null));
        });

    /// <summary>The Windows symbol map selects a code page. Without it, a Macintosh map determines presence; any other map supplies only a width.</summary>
    [Test]
    public void SymbolMapAndRomanMapHaveDifferentFallbacks() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(SymbolMap, Roman, "other", "missing")),
            Gen.Const(shape.Pick(0, 0xf000, 0xf100, 0xf200, 0x1200)),
            Gen.Const(shape.Flag()),
            Gen.Byte)).Sample(static (map, page, mapped, width) =>
        {
            const int code = 'A';
            var symbolic = map == SymbolMap;
            var platform = map switch { SymbolMap => Windows, Roman => 1, _ => 0 };
            var cmap = new PdfATrueTypeCmap(platform, 0, 0);
            cmap.Put((symbolic ? page : 0) + code, mapped ? 1 : 0);
            var tables = new PdfATrueTypeTables(Units, [0, width], 1 + 1, map == "missing" ? null : [cmap], []);
            using var doc = StructureDocuments.Open("/FontDescriptor << /Flags 4 >>");
            var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.TrueType, null), new(true, true) { TrueType = tables }, doc.Objects);
            var facts = PdfATrueTypeGlyphs.Facts(font, code);
            var present = mapped && (map == Roman || (symbolic && page != 0x1200));
            return facts == new PdfAGlyphFacts(" ", present, present || (mapped && map == "other") ? width : 0, 0);
        });

    /// <summary>A non-symbolic font looks up the name in its Unicode map, Roman map or PostScript table. Without an embedding, widths remain unknown.</summary>
    [Test]
    public void NamedGlyphsNeedAMappedProgramGlyph() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(UnicodeMap, Roman, Post, "empty", "absent")),
            Gen.Const(shape.Pick(LetterA, "badName", PdfAEncodingTables.Notdef)),
            Gen.Const(shape.Flag()),
            Gen.Byte)).Sample(static (source, name, embedded, width) =>
        {
            const int code = 'A';
            var names = Enumerable.Repeat(name, code + 1).ToArray();
            var cmap = new PdfATrueTypeCmap(source == UnicodeMap ? Windows : 1, source == UnicodeMap ? 1 : 0, 0);
            cmap.Put(code, 1);
            PdfATrueTypeCmap[]? maps = source is UnicodeMap or Roman ? [cmap] : [];
            if (source == "absent")
            {
                maps = null;
            }

            var tables = new PdfATrueTypeTables(Units, [0, width], 1 + 1, maps, source == Post ? new() { [LetterA] = 1 } : []);
            using var doc = StructureDocuments.Open("/Encoding /WinAnsiEncoding");
            var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.TrueType, null), new(embedded, embedded) { TrueType = tables }, doc.Objects)
            {
                TrueTypeNames = names,
                Encoding = new(names, null),
            };
            var present = name == LetterA && source is UnicodeMap or Roman or Post;
            return PdfATrueTypeGlyphs.Facts(font, code) == (embedded ? new PdfAGlyphFacts(name, present, present ? width : 0, 0) : new PdfAGlyphFacts(name, null, null, null));
        });
}
