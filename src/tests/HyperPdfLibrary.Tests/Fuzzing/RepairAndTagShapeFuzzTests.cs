// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Builds on every run the shapes that mutated input reaches only by chance: a lost page tree, a numbered list and short Unicode glyph names.</summary>
public sealed class RepairAndTagShapeFuzzTests
{
    /// <summary>The most pages generated.</summary>
    private const int MostPages = 4;

    /// <summary>A file with page objects but no page tree node gets a root over all of them, and one with no pages gets none.</summary>
    [Test]
    public void PagesWithoutATreeAreGivenOne() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Range(0, MostPages))).Sample(static pages =>
        {
            string[] objects = ["<< /Type /Catalog >>", .. Enumerable.Repeat("<< /Type /Page /MediaBox [0 0 10 10] >>", pages)];
            using var store = StoreOpening.Open(MiniPdf.Build(objects), null);
            var saved = PdfCompactWriter.Save(store, PdfCompactOptions.Default);
            using var reopened = StoreOpening.Open(saved, null);
            return (reopened.Catalog.GetDictionary(KnownName.Pages)?.GetInt32(KnownName.Count) ?? 0) == pages;
        });

    /// <summary>A list element is written with the numbering it was given, and with no attributes when given none.</summary>
    [Test]
    public void ListNumberingIsWrittenWhenGiven() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick<PdfListNumbering?>(null, PdfListNumbering.None, PdfListNumbering.Decimal, PdfListNumbering.LowerAlpha))).Sample(
            static numbering =>
            {
                var builder = new PdfDocumentBuilder { Version = PdfHeaderVersion.Pdf17 };
                var tags = new PdfTagTree(builder);
                _ = tags.AddElement(tags.Root, "L", new() { ListNumbering = numbering });
                builder.CatalogEntries.Set(builder.Names.Intern("StructTreeRoot"u8), PdfValue.FromReference(tags.Finish()));
                _ = builder.AddSheet(MostPages, MostPages, []);
                using var document = PdfDocumentReader.Open(builder.ToArray(), null);
                var list = PdfDocumentTagged.GetStructureTree(document)!.Roots[0].Kids[0].Element!;
                return list.Attributes.ListNumbering == (numbering?.ToString() ?? string.Empty);
            });

    /// <summary>A <c>u</c> name is a character only with four to six hexadecimal digits naming a scalar value.</summary>
    [Test]
    public void ShortUnicodeNamesAreCheckedAtEveryBound() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick("u123", "u0041", "u10FFFF", "u1234567", "v0041", "u00G1", "u110000", "uD7FF", "uD800", "uDFFF", "uE000"))).Sample(
            static name =>
            {
                var expected = name is "u0041" or "u10FFFF" or "uD7FF" or "uE000";
                return GlyphList.TryGetCodePoint(Encoding.ASCII.GetBytes(name), out _) == expected;
            });
}
