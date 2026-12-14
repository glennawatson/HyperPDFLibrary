// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks reconstructed content against the roles, page boundaries and text of generated reading nodes.</summary>
public sealed class CompositionBuilderFuzzTests
{
    /// <summary>An offset beyond the tolerance for starting a continuation line.</summary>
    private const int Indent = 12;

    /// <summary>Only aligned fragments on consecutive page ends join, including a paragraph that spans three pages.</summary>
    [Test]
    public void ParagraphContinuationRequiresTheNextPage() =>
        Gen.Select(Gen.Char['A', 'Z'], Gen.OneOf(string.Empty, ".", "!", "?", ":", ";"), Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool)
            .Sample(static (letter, punctuation, adjacent, last, first, aligned) =>
            {
                var builder = new CompositionBuilder(PdfReconstructionOptions.Default);
                var text = $"{letter}{punctuation}";
                var middle = adjacent ? 1 : 1 + 1;
                var left = aligned ? 0 : Indent;
                builder.Add(Paragraph(text, 0), 0, true, last);
                builder.Add(Paragraph("middle", left), middle, first, true);
                builder.Add(Paragraph("end.", left), middle + 1, true, false);
                builder.Finish();
                var joined = punctuation.Length == 0 && adjacent && last && first && aligned;
                string[] expected = joined ? [$"{text} middle end."] : [text, "middle end."];
                return builder.Blocks.Cast<PdfParagraph>().Select(static p => string.Concat(p.Inlines.Cast<PdfRun>().Select(static r => r.Text))).SequenceEqual(expected);
            });

    /// <summary>A figure fallback replaces only the figure, and omitted figures and form fields retain their page and origin in the notes.</summary>
    [Test]
    public void NotesIdentifyTheOmittedContent() =>
        Gen.Select(Gen.Byte, Gen.Char['A', 'Z'], Gen.Bool, Gen.Bool, Gen.Enum<PdfNodeOrigin>()).Sample(static (page, letter, fallback, hasDescription, origin) =>
        {
            var paragraph = PdfParagraph.Of(letter.ToString());
            var settings = new PdfReconstructionOptions { FigureFallback = fallback ? _ => paragraph : null };
            var builder = new CompositionBuilder(settings);
            var figure = new PdfSemanticNode(PdfSemanticRole.Figure, origin, page) { InferredAlternateText = hasDescription ? letter.ToString() : string.Empty, Bounds = new(0, 1, Indent, Indent) };
            var field = new PdfSemanticNode(PdfSemanticRole.FormField, origin, page) { Bounds = new(1, 0, Indent, Indent) };
            builder.Add(figure, page, true, false);
            builder.Add(field, page, false, true);
            builder.Finish();
            var last = builder.Notes[^1];
            if (last.PageIndex != page || last.Role != field.Role || last.Bounds != field.Bounds || last.Origin != origin)
            {
                return false;
            }

            return fallback
                ? builder.Notes.Count == 1 && ReferenceEquals(builder.Blocks.Single(), paragraph)
                : builder.Blocks.Count == 0 && builder.Notes.Count == 1 + 1 && builder.Notes[0].Bounds == figure.Bounds
                && builder.Notes[0].Message.Contains("described as", StringComparison.Ordinal) == hasDescription;
        });

    /// <summary>Makes a paragraph with the given left edge.</summary>
    /// <param name="text">The text.</param>
    /// <param name="left">The left edge.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Paragraph(string text, int left) =>
        new(PdfSemanticRole.Paragraph, PdfNodeOrigin.Tagged, 0) { Text = text, Bounds = new(left, 0, left + Indent, Indent) };
}
