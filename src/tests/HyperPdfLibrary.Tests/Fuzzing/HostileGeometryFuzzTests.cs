// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Lays out compositions whose sizes are extreme or not numbers at all. Whatever the sizes, layout ends, and does not add
/// pages without end.
/// </summary>
public sealed class HostileGeometryFuzzTests
{
    /// <summary>The longest tape a document is built from.</summary>
    private const int TapeLength = 200;

    /// <summary>The number of documents to lay out.</summary>
    private const int Samples = 3000;

    /// <summary>The ordinary width of a page.</summary>
    private const float PageWidth = 300F;

    /// <summary>The ordinary height of a page.</summary>
    private const float PageHeight = 200F;

    /// <summary>The ordinary margin.</summary>
    private const float Margin = 20F;

    /// <summary>An ordinary size.</summary>
    private const float Ordinary = 80F;

    /// <summary>An ordinary small size.</summary>
    private const float Small = 2F;

    /// <summary>The most blocks of a document.</summary>
    private const int MostBlocks = 4;

    /// <summary>The most columns of a section.</summary>
    private const int MostColumns = 3;

    /// <summary>The kinds of block.</summary>
    private const int BlockKinds = 5;

    /// <summary>The kind of block that is a frame.</summary>
    private const int FrameKind = 2;

    /// <summary>The kind of block that is a rule.</summary>
    private const int RuleKind = 3;

    /// <summary>The most rows a cell spans.</summary>
    private const int MostSpan = 3;

    /// <summary>The most header rows.</summary>
    private const int MostRepeated = 2;

    /// <summary>The most pages a few short blocks reach: a narrow enough page takes one character a line.</summary>
    private const int FewPages = 5_000;

    /// <summary>Sizes no page could have.</summary>
    private static readonly float[] Extremes = [0F, 0.001F, 1e4F, 1e9F, 1e30F, -1e30F, float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue];

    /// <summary>
    /// Layout ends in a bounded number of pages, or the sizes are refused: by the check of the page or grid, or because an
    /// item still asks for pages after the most one item may have.
    /// </summary>
    [Test]
    public void ExtremeSizesDoNotAddPagesWithoutEnd() =>
        Choices.Tape(TapeLength).Sample(
            static tape =>
            {
                try
                {
                    return CompositionKit.Layout(Build(new(tape))).Pages.Count < FewPages;
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or PdfException)
                {
                    return true;
                }
            },
            iter: Samples);

    /// <summary>Picks a size: often an ordinary one, sometimes one no page could have.</summary>
    /// <param name="choices">The choices.</param>
    /// <param name="ordinary">The ordinary size.</param>
    /// <returns>The size.</returns>
    private static float Size(Choices choices, float ordinary)
    {
        if (!choices.Uncommon())
        {
            return ordinary;
        }

        return choices.Rare() ? -ordinary : choices.Pick(Extremes);
    }

    /// <summary>Builds a document of one section.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The composition.</returns>
    private static PdfComposition Build(Choices choices)
    {
        var creator = CompositionKit.CreateCreator(false);
        var setup = new PdfPageSetup
        {
            Size = new(Size(choices, PageWidth), Size(choices, PageHeight)),
            MarginTop = Size(choices, Margin),
            MarginBottom = Size(choices, Margin),
            MarginLeft = Size(choices, Margin),
            MarginRight = Size(choices, Margin),
            Gutter = Size(choices, 0F),
        };
        var blocks = new List<PdfBlock>();
        var count = choices.Between(1, MostBlocks);
        for (var i = 0; i < count; i++)
        {
            blocks.Add(Block(choices));
        }

        var columns = choices.Uncommon() ? new PdfColumns(choices.Between(1, MostColumns)) { Gap = Size(choices, Ordinary), Balance = choices.Flag() } : null;
        var section = new PdfSection(blocks) { Setup = setup, Columns = columns };
        return new(CompositionKit.CreateStyles(creator), [section]);
    }

    /// <summary>Builds one block.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The block.</returns>
    private static PdfBlock Block(Choices choices) => choices.Next(BlockKinds) switch
    {
        0 => Paragraph(choices),
        1 => Grid(choices),
        FrameKind => new PdfFrame([Paragraph(choices)]) { Width = Size(choices, Ordinary), Height = Size(choices, Ordinary), Left = Size(choices, 0F), Top = Size(choices, 0F) },
        RuleKind => new PdfRule { Thickness = Size(choices, Small), SpaceBefore = Size(choices, Small), SpaceAfter = Size(choices, Small) },
        _ => new PdfCustomBlock(new Tall(Size(choices, Ordinary), Size(choices, PageWidth), Size(choices, PageHeight))) { SpaceBefore = Size(choices, 0F) },
    };

    /// <summary>Builds a paragraph, sometimes with a footnote.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The paragraph.</returns>
    private static PdfParagraph Paragraph(Choices choices)
    {
        var format = new PdfParagraphFormat
        {
            LeftIndent = Size(choices, 0F),
            RightIndent = Size(choices, 0F),
            FirstLineIndent = Size(choices, 0F),
            SpaceBefore = Size(choices, Small),
            SpaceAfter = Size(choices, Small),
            LineSpacing = Size(choices, Small),
            LineSpacingRule = choices.Pick(PdfLineSpacingRule.Multiple, PdfLineSpacingRule.Exactly, PdfLineSpacingRule.AtLeast),
            KeepTogether = choices.Flag(),
            KeepWithNext = choices.Flag(),
        };
        List<PdfInline> inlines = [new PdfRun("some words that wrap onto more than one line of a narrow page")];
        if (choices.Uncommon())
        {
            inlines.Add(new PdfFootnote([PdfParagraph.Of("a note")]));
        }

        return new(inlines) { Format = format, CharacterFormat = new() { Size = Size(choices, CompositionKit.BodySize) } };
    }

    /// <summary>Builds a grid of a few rows, with a cell that may span down.</summary>
    /// <param name="choices">The choices.</param>
    /// <returns>The grid.</returns>
    private static PdfGrid Grid(Choices choices)
    {
        var rows = new List<PdfGridRow>
        {
            new([new([Paragraph(choices)]) { RowSpan = choices.Between(1, MostSpan) }, new([Paragraph(choices)])]) { MinHeight = Size(choices, 0F) },
            new([new([Paragraph(choices)])]) { MinHeight = Size(choices, 0F), KeepWithNext = choices.Flag() },
            new([new([Block(choices)]), new([])]) { MinHeight = Size(choices, 0F) },
        };
        return new([PdfGridColumn.Star(Size(choices, Small)), PdfGridColumn.Fixed(Size(choices, Ordinary))], rows)
        {
            HeaderRows = choices.Between(0, MostRepeated),
            FooterRows = choices.Between(0, 1),
            Width = choices.Uncommon() ? Size(choices, PageHeight) : null,
            SpaceBefore = Size(choices, Small),
        };
    }

    /// <summary>A component of a chosen size with one place it may break.</summary>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <param name="breakAt">Where it may break.</param>
    private sealed class Tall(float width, float height, float breakAt) : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(width, height) { BreakPoints = [breakAt] };

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => canvas.FillRectangle(new(0F, 0F, Small, Small), PdfCanvasColor.Black);
    }
}
