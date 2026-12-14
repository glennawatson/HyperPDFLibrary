// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Lays out short pages full of footnotes, deep layers, words with invisible break characters and components broken into
/// pieces.
/// </summary>
public sealed class LayoutEdgeFuzzTests
{
    /// <summary>The longest tape a document is built from.</summary>
    private const int TapeLength = 300;

    /// <summary>The number of documents.</summary>
    private const int Samples = 600;

    /// <summary>The most paragraphs.</summary>
    private const int MostParagraphs = 6;

    /// <summary>The most parts of a paragraph.</summary>
    private const int MostParts = 8;

    /// <summary>The most repeats of a note's words.</summary>
    private const int MostRepeats = 30;

    /// <summary>The most columns.</summary>
    private const int MostColumns = 3;

    /// <summary>The most layers, past the depth the order is written to.</summary>
    private const int MostLayers = 45;

    /// <summary>The shortest page.</summary>
    private const int ShortestPage = 90;

    /// <summary>The tallest page.</summary>
    private const int TallestPage = 260;

    /// <summary>The most pieces of a component.</summary>
    private const int MostPieces = 8;

    /// <summary>The height of each piece.</summary>
    private const int PieceHeight = 10;

    /// <summary>Half a point, past a whole number.</summary>
    private const float HalfPoint = 0.5F;

    /// <summary>The words of paragraphs, with break characters first, after a space and alone.</summary>
    private static readonly string[] Words = ["word ", "­soft", "a ­b", "​zero", "x​ ", " ​", "long­er ", "-", "one two three "];

    /// <summary>A document of any of these is laid out and written.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task ShortPagesOfNotesAreWritten(CancellationToken cancellationToken) =>
        Choices.Tape(TapeLength).SampleAsync(
            async tape =>
            {
                var choices = new Choices(tape);
                var creator = CompositionKit.CreateCreator(choices.Flag());
                var composition = Build(choices, creator);
                var report = await PdfComposer.ComposeAsync(creator, composition, null, cancellationToken);
                return report.PageCount > 0 && creator.ToArray().Length > 0;
            },
            iter: Samples);

    /// <summary>Every point of a component is drawn in exactly one of the pieces it is broken into.</summary>
    [Test]
    public void EveryPointIsInOnePiece() =>
        Gen.Select(Gen.Int[1, MostPieces], Gen.Int[0, (MostPieces * PieceHeight) - 1], Gen.Bool).Sample(
            static (pieces, offset, unplaced) =>
            {
                var height = pieces * PieceHeight;

                // Halfway between whole numbers, so that no point lies on the edge of a piece.
                var anchor = unplaced ? float.NaN : (offset % height) + HalfPoint;
                var holding = 0;
                for (var i = 0; i < pieces; i++)
                {
                    var top = height - (i * PieceHeight);
                    holding += CustomBlockFlow.IsInPiece(anchor, top, top - PieceHeight, i == 0, i == pieces - 1) ? 1 : 0;
                }

                return holding == 1;
            });

    /// <summary>Builds a paragraph of words, some with footnotes.</summary>
    /// <param name="choices">The choices.</param>
    /// <param name="layer">The layer, or <see langword="null"/>.</param>
    /// <returns>The paragraph.</returns>
    private static PdfParagraph Paragraph(Choices choices, string? layer)
    {
        var inlines = new List<PdfInline>();
        var parts = choices.Between(1, MostParts);
        for (var i = 0; i < parts; i++)
        {
            inlines.Add(new PdfRun(choices.Pick(Words)));
            if (!choices.Flag())
            {
                continue;
            }

            var note = string.Concat(Enumerable.Repeat("note words ", choices.Between(1, MostRepeats)));
            inlines.Add(new PdfFootnote([PdfParagraph.Of(note)]));
        }

        return new(inlines)
        {
            Layer = layer,
            SpanColumns = choices.Rare(),
            Format = new() { WidowControl = choices.Flag(), KeepTogether = choices.Uncommon(), KeepWithNext = choices.Uncommon(), PageBreakBefore = choices.Uncommon() ? true : null },
            AssociatedFiles = choices.Uncommon() ? [new("note.txt", new byte[1]) { MimeType = "text/plain" }] : [],
        };
    }

    /// <summary>Builds a component block that carries a file.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The block.</returns>
    private static PdfCustomBlock Drawing(Choices choices) => new(new Box(choices.Between(1, ShortestPage)))
    {
        AlternativeText = choices.Flag() ? "A box" : null,
        AssociatedFiles = [new("box.txt", new byte[1]) { MimeType = "text/plain" }],
    };

    /// <summary>Builds a block: a paragraph, a grid or a component.</summary>
    /// <param name="choices">The choices.</param>
    /// <param name="layer">The layer, or <see langword="null"/>.</param>
    /// <returns>The block.</returns>
    private static PdfBlock Block(Choices choices, string? layer)
    {
        if (choices.Uncommon())
        {
            return Table(choices, layer);
        }

        if (choices.Uncommon())
        {
            return Drawing(choices);
        }

        var paragraph = Paragraph(choices, layer);
        return choices.Uncommon() ? PdfCaption.Figure(paragraph, "A figure") : paragraph;
    }

    /// <summary>Builds a grid of one tall cell, whose paragraphs are on layers and carry files, so that it is split over pages.</summary>
    /// <param name="choices">The choices.</param>
    /// <param name="layer">The layer, or <see langword="null"/>.</param>
    /// <returns>The grid.</returns>
    private static PdfGrid Table(Choices choices, string? layer)
    {
        var content = new PdfBlock[choices.Between(1, MostParagraphs)];
        for (var i = 0; i < content.Length; i++)
        {
            content[i] = Paragraph(choices, layer);
        }

        return new([PdfGridColumn.Star(1F)], [new([new(content)])]);
    }

    /// <summary>Builds a document.</summary>
    /// <param name="choices">The choices.</param>
    /// <param name="creator">The document it goes into.</param>
    /// <returns>The composition.</returns>
    private static PdfComposition Build(Choices choices, PdfDocumentCreator creator)
    {
        var layers = new PdfLayerDefinition[choices.Uncommon() ? choices.Between(1, MostLayers) : 0];
        for (var i = 0; i < layers.Length; i++)
        {
            layers[i] = new($"L{i}") { Parent = i > 0 ? $"L{i - 1}" : null };
        }

        var blocks = new PdfBlock[choices.Between(1, MostParagraphs)];
        for (var i = 0; i < blocks.Length; i++)
        {
            var layer = layers.Length > 0 ? $"L{choices.Next(layers.Length)}" : null;
            blocks[i] = Block(choices, layer);
        }

        var section = new PdfSection(blocks)
        {
            Setup = CompositionKit.CreateSetup(choices.Between(ShortestPage, TallestPage)),
            Columns = choices.Flag() ? new(choices.Between(1, MostColumns)) { Balance = choices.Flag() } : null,
        };
        return new(CompositionKit.CreateStyles(creator), [section]) { Title = "Fuzz", Author = "Fuzz", Layers = layers };
    }

    /// <summary>Draws a filled square.</summary>
    /// <param name="side">The length of a side.</param>
    private sealed class Box(float side) : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(side, side);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => canvas.FillRectangle(new(0F, 0F, side, side), PdfCanvasColor.Black);
    }
}
