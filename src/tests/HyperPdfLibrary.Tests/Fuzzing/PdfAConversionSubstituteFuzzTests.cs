// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font substitution at the boundary between loading an open face and writing a subset.</summary>
public sealed class PdfAConversionSubstituteFuzzTests
{
    /// <summary>When every code names an unavailable glyph and none is used, there is nothing to embed and the original font stays in place.</summary>
    [Test]
    public void AnUnusedFontWithNoMatchingGlyphsIsNotReplaced() =>
        Gen.OneOf("unknownOne", "unknownTwo").Sample(static glyph =>
        {
            const int firstExtra = 4;
            var entries = string.Concat(Enumerable.Repeat($"/{glyph} ", byte.MaxValue + 1));
            using var doc = StructureDocuments.Open("/Font 4 0 R", $"<< /BaseFont /Helvetica /Subtype /Type1 /Encoding << /Differences [0 {entries}] >> >>");
            var font = StructureDocuments.Dictionary(doc, firstExtra);
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            var error = PdfAConversionSubstitute.Embed(session, new(firstExtra, 0), font, null, false);
            return error is null && ReferenceEquals(font, StructureDocuments.Dictionary(doc, firstExtra));
        });

    /// <summary>The original font object is untouched when a substitute is absent, damaged, missing outlines or unable to match a shown width.</summary>
    [Test]
    public void RejectedProgramsNeverReplaceTheDictionary() =>
        Gen.Select(Gen.OneOf("missing", "short", "outlines", "whole"), Gen.Bool, Gen.OneOf(StandardFont.CourierBold, StandardFont.Helvetica, StandardFont.TimesItalic))
            .Sample(static (kind, mismatch, standard) =>
            {
                const int fontNumber = 4;
                var metrics = StandardFonts.Get(standard);
                using var doc = StructureDocuments.Open("/Font 4 0 R", $"<< /Subtype /Type1 /BaseFont /{metrics.Name} {(mismatch ? "/FirstChar 65 /Widths [2.5]" : string.Empty)} >>");
                using var budget = FuzzInputs.Budget();
                var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
                var font = StructureDocuments.Dictionary(doc, fontNumber);
                var face = PdfAFontEmbedding.FaceOf(standard);
                var bytes = kind switch { "missing" => null, "short" => [1], _ => BundledFaces.Decode(face.Family, face.Bold, face.Italic)! };
                if (kind == "outlines")
                {
                    var tag = bytes.AsSpan().IndexOf("glyf"u8);
                    bytes![tag] = (byte)'x';
                }

                var reason = PdfAConversionSubstitute.EmbedProgram(session, new(fontNumber, 0), font, standard, bytes, ['A'], false);
                var accepted = !mismatch && kind == "whole";
                var result = StructureDocuments.Dictionary(doc, fontNumber);
                return (reason is null) == accepted && result.IsName(KnownName.Subtype, KnownName.TrueType) == accepted && ReferenceEquals(result, font) != accepted;
            });
}
