// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks width table indexing across the range of PDF integers.</summary>
public sealed class PdfASimpleWidthsFuzzTests
{
    /// <summary>An empty or malformed widths entry has no listed width. A code within declared bounds can still have a missing or nonnumeric array slot.</summary>
    [Test]
    public void DeclaredRangeAndArrayExtentAreIndependent() =>
        Gen.Select(Gen.OneOf("[]", "[7]", "[null]", "true"), Gen.OneOf(-1, 0, 1, 1 + 1)).Sample(static (array, code) =>
        {
            using var doc = StructureDocuments.Open($"/FirstChar 0 /LastChar 1 /Widths {array} /FontDescriptor << /MissingWidth 1 >>");
            var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.Type1, null), PdfAFontProgram.Missing, doc.Objects);
            double? expected = 1;
            if (array is "[7]" or "[null]" && code is 0 or 1)
            {
                const int listed = 7;
                expected = code == 0 && array == "[7]" ? listed : null;
            }

            return Nullable.Equals(PdfASimpleWidths.Width(font, code, true), expected);
        });

    /// <summary>A distant FirstChar cannot wrap around and select the first width.</summary>
    [Test]
    public void ALongCodeOffsetCannotAliasAListedWidth() =>
        Gen.Select(Gen.OneOf(long.MinValue, -(1L + uint.MaxValue), 0L), Gen.Byte).Sample(static (first, width) =>
        {
            using var doc = StructureDocuments.Open("/Widths [0] /LastChar 0");
            doc.Catalog.Set(KnownName.FirstChar, PdfValue.FromInteger(first));
            var widths = new PdfArray(doc.Objects);
            widths.Add(PdfValue.FromInteger(width));
            doc.Catalog.Set(KnownName.Widths, PdfValue.FromArray(widths));
            var font = new PdfAGlyphFont(new(doc.Catalog, PdfAFontKind.TrueType, null), PdfAFontProgram.Missing, doc.Objects);
            return Nullable.Equals(PdfASimpleWidths.Width(font, 0, false), first == 0 ? (double?)width : null);
        });
}
