// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the glyph metrics and glyph indices taken from a font dictionary.</summary>
public sealed class PdfAGlyphFontsFuzzTests
{
    /// <summary>The plain Helvetica name.</summary>
    private const string Helvetica = "/Helvetica";

    /// <summary>Only the exact standard font names have metrics without a descriptor. Symbol and ZapfDingbats do not use the standard text encoding.</summary>
    [Test]
    public void MetricsAreNotInheritedByAliasesOrDescribedFonts() =>
        Gen.Select(Gen.OneOf("null", Helvetica, "/Symbol", "/ZapfDingbats", "/Arial", "/Unknown"), Gen.OneOf("null", "<< >>", "<< /Flags 1 >>"), Gen.Bool)
            .Sample(
                static (name, descriptor, differences) =>
                {
                    using var doc = StructureDocuments.Open($"/BaseFont {name} /FontDescriptor {descriptor} /Encoding {(differences ? "<< /Differences [65 /Z] >>" : "null")}");
                    using var budget = FuzzInputs.Budget();
                    var context = new PdfAValidationContext(doc, PdfALevel.PdfA1B, budget.Token);
                    var use = new PdfAFontUse(doc.Catalog, PdfAFontKind.Type1, null);
                    var font = PdfAGlyphFonts.Create(context, use);
                    var standard = descriptor != "<< /Flags 1 >>" && name is Helvetica or "/Symbol" or "/ZapfDingbats";
                    return ReferenceEquals(font, PdfAGlyphFonts.Create(context, use)) && font.Metrics.HasValue == standard
                        && (!standard || (font.Metrics?.Name == name[1..] && (font.Encoding.Base.Length > 0) == (name == Helvetica)));
                },
                iter: FuzzInputs.CombinedCases);

    /// <summary>The CID-to-glyph table consists of complete big-endian pairs. An unreadable table is empty rather than an implicit identity mapping.</summary>
    [Test]
    public void ReadCompleteGlyphIdsOnly() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (high, low, odd, closed) =>
        {
            using var doc = StructureDocuments.Open("/DescendantFonts [<< >>]");
            using var budget = FuzzInputs.Budget();
            var stream = closed ? PdfAFontStreamsFuzzTests.ClosedStream(low) : new PdfStream(new(doc.Objects), odd ? [high, low, low] : [high, low]);
            PdfAFontFacts.Descendant(doc.Catalog)!.Set(KnownName.CIDToGIDMap, PdfValue.FromStream(stream));
            var font = PdfAGlyphFonts.Create(new(doc, PdfALevel.PdfA2B, budget.Token), new(doc.Catalog, PdfAFontKind.Type0, null));
            return closed ? font.CidToGid is [] : font.CidToGid is [var glyph] && glyph == BinaryPrimitives.ReadUInt16BigEndian([high, low]);
        });
}
