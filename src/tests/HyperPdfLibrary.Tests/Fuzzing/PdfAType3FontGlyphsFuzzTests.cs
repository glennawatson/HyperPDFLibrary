// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Type 3 character procedures and their independent program and dictionary widths.</summary>
public sealed class PdfAType3FontGlyphsFuzzTests
{
    /// <summary>An available procedure.</summary>
    private const string Direct = "direct";

    /// <summary>An unavailable procedure stream.</summary>
    private const string Closed = "closed";

    /// <summary>A name or a token without digits cannot declare a width. A readable numeric prefix is accepted by the lenient number reader.</summary>
    [Test]
    public void FirstOperandSuppliesTheReadableWidth() =>
        Gen.OneOf("/width", "1..2", "+-", "--1").Sample(static token =>
        {
            using var doc = StructureDocuments.Open(
                "/CharProcs << /A 4 0 R >> /Encoding << /Differences [65 /A] >> /FontDescriptor << /MissingWidth -1 >>",
                MiniPdf.Stream(string.Empty, $"{token} 0 d0"));
            using var budget = FuzzInputs.Budget();
            var font = PdfAGlyphFonts.Create(new(doc, PdfALevel.PdfA2U, budget.Token), new(doc.Catalog, PdfAFontKind.Type3, null));
            var expected = token == "1..2" ? 1 : -1;
            return PdfAType3FontGlyphs.Facts(font, 'A', budget.Token).ProgramWidth.Equals((double)expected) && PdfAGlyphUnicode.Text(font, 'A', PdfAClaim.Part2) == "A";
        });

    /// <summary>Only d0 at its second operand or d1 at its sixth declares a width. Missing or unreadable procedures fall back to MissingWidth.</summary>
    [Test]
    public void WidthComesFromTheFirstGlyphOperator() =>
        Gen.Select(Gen.Byte, Gen.OneOf("0 d0", "0 0 0 1 1 d1", "d0", "0 wrong"), Gen.OneOf("absent", "other", Direct, Closed), Gen.Bool)
            .Sample(
                static (width, rest, kind, named) =>
                {
                    var procs = kind switch { "absent" => string.Empty, "other" => "/CharProcs << /Z 4 0 R >>", _ => "/CharProcs << /Z null /A 4 0 R >>" };
                    using var doc = StructureDocuments.Open(
                        $"/Subtype /Type3 /FirstChar 65 /LastChar 65 /Widths [1] /FontDescriptor << /MissingWidth -1 >> {procs} {(named ? "/Encoding << /Differences [65 /A] >>" : string.Empty)}",
                        MiniPdf.Stream(string.Empty, string.Create(CultureInfo.InvariantCulture, $"{width} {rest}")));
                    const int proc = 4;
                    if (kind == Closed)
                    {
                        StoreEditing.Replace(doc.Objects, new(proc, 0), PdfValue.FromStream(PdfAFontStreamsFuzzTests.ClosedStream(width)));
                    }

                    using var budget = FuzzInputs.Budget();
                    var use = new PdfAFontUse(doc.Catalog, PdfAFontKind.Type3, null);
                    var font = PdfAGlyphFonts.Create(new(doc, PdfALevel.PdfA2B, budget.Token), use);
                    var glyph = PdfAType3FontGlyphs.Facts(font, 'A', budget.Token);
                    var present = named && kind is Direct or Closed;
                    var readable = named && kind == Direct && rest is "0 d0" or "0 0 0 1 1 d1";
                    return glyph.Present == present && glyph.ProgramWidth.Equals((double)(readable ? width : -1)) && glyph.DictionaryWidth is 1
                        && PdfAGlyphUnicode.Text(font, 'A', PdfAClaim.Part1) is null;
                },
                iter: FuzzInputs.CombinedCases);
}
