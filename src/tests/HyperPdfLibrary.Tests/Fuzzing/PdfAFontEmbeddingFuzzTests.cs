// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font embedding decisions independently of whether a reader can substitute a system font.</summary>
public sealed class PdfAFontEmbeddingFuzzTests
{
    /// <summary>The composite font subtype.</summary>
    private const string Composite = "Type0";

    /// <summary>The style of each standard text face is preserved when selecting its substitute.</summary>
    [Test]
    public void TextFacesPreserveWeightAndSlant() =>
        Gen.Enum<StandardFont>().Where(static face => face is >= StandardFont.Courier and <= StandardFont.TimesItalic).Sample(static face =>
        {
            var style = PdfAFontEmbedding.FaceOf(face);
            var name = face.ToString();
            var slanted = name.EndsWith("Oblique", StringComparison.Ordinal) || name.EndsWith("Italic", StringComparison.Ordinal);
            return style.Bold == name.Contains("Bold", StringComparison.Ordinal) && style.Italic == slanted;
        });

    /// <summary>The descriptor on a composite font's descendant supplies its program. Only simple text fonts have substitutes.</summary>
    [Test]
    public void EmbeddingOwnerAndSubstitutionAreDifferentQuestions() =>
        Gen.Select(Gen.OneOf(Composite, "Type1", "MMType1", "TrueType", "Type3", "Other"), Gen.Bool, Gen.Bool).Sample(static (kind, descendant, embedded) =>
        {
            var descriptor = embedded ? "/FontDescriptor << /FontFile2 4 0 R >>" : string.Empty;
            var child = descendant ? $"/DescendantFonts [<< {descriptor} >>]" : string.Empty;
            using var doc = StructureDocuments.Open($"/Type /Font /Subtype /{kind} /BaseFont /Helvetica {(kind == Composite ? child : descriptor)}", MiniPdf.Stream(string.Empty, "data"));
            var simple = kind is "Type1" or "MMType1" or "TrueType";
            return PdfAFontEmbedding.IsNotEmbedded(doc.Catalog) == (!embedded && (simple || (kind == Composite && descendant)))
                && (PdfAFontEmbedding.Substitutable(doc.Objects, doc.Catalog) == StandardFont.Helvetica) == simple;
        });

    /// <summary>A used font that cannot be matched is refused. If text collection cannot run the page, it must not assume the font is unused.</summary>
    [Test]
    public void UnknownUsageCannotSkipUnmatchedFonts() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (unreadable, known) =>
        {
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Contents 5 0 R /Resources << /Font << /F 4 0 R >> >>",
                $"<< /Type /Font /Subtype /Type1 /BaseFont /{(known ? "Helvetica" : "Unknown")} >>",
                MiniPdf.Stream(string.Empty, "BT /F 10 Tf (A) Tj ET"));
            using var budget = FuzzInputs.Budget();
            const int contentNumber = 5;
            if (unreadable)
            {
                StoreEditing.Replace(doc.Objects, new(contentNumber, 0), PdfValue.FromStream(PdfAFontStreamsFuzzTests.ClosedStream(1)));
            }

            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            PdfAFontEmbedding.Apply(session);
            return session.HasProblems == (unreadable || !known);
        });
}
