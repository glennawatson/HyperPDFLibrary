// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks that a small input cannot make layout or reading take pages, lines or memory without end.</summary>
public sealed class HostileInputTests
{
    /// <summary>The text of a paragraph.</summary>
    private const string SomeText = "Text.";

    /// <summary>A row height no number of pages could hold.</summary>
    private const float HugeHeight = 1e9F;

    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 200F;

    /// <summary>The rows the spanning cell of a grid covers.</summary>
    private const int SpannedRows = 2;

    /// <summary>More pages than any of these inputs needs.</summary>
    private const int FewPages = 10;

    /// <summary>The nested groups of a use bomb; each draws the one before ten times.</summary>
    private const int BombLevels = 9;

    /// <summary>The times each level of a use bomb draws the level below.</summary>
    private const int BombFanOut = 10;

    /// <summary>The segments of a large clip path, and the shapes it is applied to.</summary>
    private const int ClipSize = 2_000;

    /// <summary>A span no table has.</summary>
    private const int HugeSpan = 2_000_000_000;

    /// <summary>The columns of a Markdown table too wide to be one.</summary>
    private const int TooManyColumns = 2_000;

    /// <summary>The rows and columns of a Markdown table of short rows.</summary>
    private const int ShortRows = 2_000;

    /// <summary>The columns of a Markdown table of short rows.</summary>
    private const int WideColumns = 200;

    /// <summary>The most cells the short rows may be filled out to: the padding allowed and one for each row.</summary>
    private const int MostCells = 14_000;

    /// <summary>The characters of a long footnote and address.</summary>
    private const int LongText = 10_000;

    /// <summary>The times the footnote and address are repeated.</summary>
    private const int Repeats = 1_000;

    /// <summary>More copies than the limit on repeated text allows of them.</summary>
    private const int Copies = 200;

    /// <summary>A margin that is not a number is refused.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task MarginsThatAreNotNumbersAreRefused()
    {
        var creator = CompositionKit.CreateCreator(false);
        var setup = CompositionKit.CreateSetup(PageHeight) with { MarginTop = float.NaN };
        var section = new PdfSection([PdfParagraph.Of(SomeText)]) { Setup = setup };
        var composition = new PdfComposition(CompositionKit.CreateStyles(creator), [section]);

        await Assert.That(() => CompositionKit.Layout(composition)).Throws<ArgumentException>();
    }

    /// <summary>A row whose least height is infinite is refused.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RowHeightsThatAreNotFiniteAreRefused()
    {
        var creator = CompositionKit.CreateCreator(false);
        var row = new PdfGridRow([new([PdfParagraph.Of(SomeText)])]) { MinHeight = float.PositiveInfinity };
        var composition = CompositionKit.Compose(creator, PageHeight, new PdfGrid([PdfGridColumn.Star(1F)], [row]));

        await Assert.That(() => CompositionKit.Layout(composition)).Throws<ArgumentException>();
    }

    /// <summary>A gradient with a negative radius is drawn as one with none.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task NegativeGradientRadiiAreDrawn()
    {
        const string Svg = "<svg xmlns='http://www.w3.org/2000/svg'><radialGradient id='g' r='-1'><stop offset='0'/>"
            + "<stop offset='1' stop-color='red'/></radialGradient><rect width='9' height='9' fill='url(#g)'/></svg>";
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, new PdfCustomBlock(PdfSvgImage.Parse(Svg)));

        var written = await CompositionKit.WriteAsync(creator, composition, null);

        await Assert.That(written.Report.PageCount).IsEqualTo(1);
    }

    /// <summary>A position that is not a number counts as the top of the column, so that what is there is placed.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task PositionsThatAreNotNumbersAreTheTopOfTheColumn()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(SomeText));
        var layout = CompositionKit.Layout(composition);
        var geometry = PageGeometry.For(composition.Sections[0].Setup, 1, 0F, 0F);
        var cursor = new FlowCursor(new(composition, DateTimeOffset.UnixEpoch, false), layout.Pages[0], geometry, layout) { Y = float.NaN };

        await Assert.That(cursor.AtTop).IsTrue();
        await Assert.That(cursor.AtPageTop).IsTrue();
    }

    /// <summary>A very tall row beside a cell spanning down to a later row does not make a blank page for every page's height of it.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RowsFarBelowASpanningCellDoNotAddBlankPagesWithoutEnd()
    {
        var creator = CompositionKit.CreateCreator(false);
        var spanning = new PdfGridCell([PdfParagraph.Of("Spans")]) { RowSpan = SpannedRows };
        var beside = new PdfGridCell([PdfParagraph.Of("Beside")]);
        var below = new PdfGridCell([PdfParagraph.Of("Below")]);
        var grid = new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], [new([spanning, beside]) { MinHeight = HugeHeight }, new([below])]);

        var layout = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, grid));

        await Assert.That(layout.Pages.Count).IsLessThan(FewPages);
    }

    /// <summary>A field below a drawing millions of points tall is too far off the page to keep its size, and gets no widget.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FieldsPushedFarOffThePageGetNoWidget(CancellationToken cancellationToken)
    {
        var creator = CompositionKit.CreateCreator(false);
        var field = new PdfFormField(PdfFieldType.Text, "lost") { Height = 1F };
        var composition = CompositionKit.Compose(creator, PageHeight, new PdfFrame([new PdfCustomBlock(new FarBelow()), new PdfParagraph([field])]));

        var report = await PdfComposer.ComposeAsync(creator, composition, null, cancellationToken);

        await Assert.That(report.FormWidgets).IsEmpty();
        await Assert.That(creator.ToArray().Length).IsGreaterThan(0);
    }

    /// <summary>A table row that would be split over pages without end is refused.</summary>
    /// <param name="fontSize">The size of the cell's text.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(float.PositiveInfinity)]
    [Arguments(float.NaN)]
    [Arguments(float.MaxValue)]
    public async Task TableRowsThatNeverEndAreRefused(float fontSize)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var table = new PdfFlowTable([new([new PdfTableCell(SomeText) { FontSize = fontSize }]) { Height = PageHeight }]);

        await Assert.That(() => creator.AddFlow([table], CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A span that would size a grid of billions of columns, or reach past the last row, is refused.</summary>
    /// <param name="columns">The columns spanned.</param>
    /// <param name="rows">The rows spanned.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(int.MaxValue, 1)]
    [Arguments(10_000_000, 1)]
    [Arguments(1, int.MaxValue)]
    public async Task HugeSpansAreRefused(int columns, int rows)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var cell = new PdfTableCell(SomeText) { ColumnSpan = columns, RowSpan = rows };
        var table = new PdfFlowTable([new([new PdfTableCell(SomeText)]), new([cell])]);

        await Assert.That(() => creator.AddFlow([table], CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>A tab that would expand to a huge run of spaces is refused.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task HugeTabStopsInCodeAreRefused()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var code = new PdfFlowCodeBlock($"\t{SomeText}") { TabSpaces = int.MaxValue };

        await Assert.That(() => creator.AddFlow([code], CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A page size that is not finite is refused, not written as a page with no area.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(float.NaN, PageHeight)]
    [Arguments(PageHeight, float.PositiveInfinity)]
    public async Task PagesOfNoFiniteSizeAreRefused(float width, float height)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);

        await Assert.That(() => creator.BeginPage(width, height)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Groups that each use the one before many times over are refused.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task UseElementsThatMultiplyAreRefused()
    {
        var svg = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg'><defs><path id='l0' d='M0 0L1 1'/>");
        for (var level = 1; level <= BombLevels; level++)
        {
            _ = svg.Append(CultureInfo.InvariantCulture, $"<g id='l{level}'>");
            for (var i = 0; i < BombFanOut; i++)
            {
                _ = svg.Append(CultureInfo.InvariantCulture, $"<use href='#l{level - 1}'/>");
            }

            _ = svg.Append("</g>");
        }

        var text = svg.Append(CultureInfo.InvariantCulture, $"</defs><use href='#l{BombLevels}'/></svg>").ToString();

        await Assert.That(() => PdfSvgImage.Parse(text)).Throws<FormatException>();
    }

    /// <summary>A large clip path applied to many shapes is written for each, so it counts for each.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task LargeClipPathsOnManyShapesAreRefused()
    {
        var svg = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg'><clipPath id='c'><path d='M0 0");
        for (var i = 0; i < ClipSize; i++)
        {
            _ = svg.Append("L1 1");
        }

        _ = svg.Append("'/></clipPath><g clip-path='url(#c)'>");
        for (var i = 0; i < ClipSize; i++)
        {
            _ = svg.Append("<rect width='1' height='1'/>");
        }

        var text = svg.Append("</g></svg>").ToString();
        var options = new PdfSvgOptions { MaximumLength = text.Length };

        await Assert.That(() => PdfSvgImage.Parse(text, options)).Throws<FormatException>();
    }

    /// <summary>A file's claimed spans are cut to sizes that arrays can be made for.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task HugeSpansDoNotSizeArrays()
    {
        var table = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, 0);
        var row = new PdfSemanticNode(PdfSemanticRole.TableRow, PdfNodeOrigin.Tagged, 0);
        row.Add(new(PdfSemanticRole.TableCell, PdfNodeOrigin.Tagged, 0) { ColumnSpan = HugeSpan, RowSpan = HugeSpan });
        row.Add(new(PdfSemanticRole.TableCell, PdfNodeOrigin.Tagged, 0) { ColumnSpan = HugeSpan });
        table.Add(row);

        var options = PdfTableReadOptions.Default;
        var builder = new LogicalTableBuilder(options);
        builder.Add(new(table, 0, true, true, options.MaximumColumns));
        var read = builder.Finish().Tables[0];

        await Assert.That(read.ColumnCount).IsEqualTo(options.MaximumColumns);
        await Assert.That(read.RowCount).IsEqualTo(options.MaximumRowSpan);
        await Assert.That(read.ToGrid().Length).IsEqualTo(options.MaximumRowSpan);
    }

    /// <summary>A delimiter row of thousands of columns is text, not a table.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task MarkdownTablesTooWideToReadStayText()
    {
        var markdown = $"|h|\n{string.Concat(Enumerable.Repeat("|-", TooManyColumns))}|\n|c|";

        var blocks = PdfMarkdown.Convert(markdown, null, CancellationToken.None).Blocks;

        await Assert.That(blocks.OfType<PdfGrid>().Any()).IsFalse();
    }

    /// <summary>Short rows of a wide table are filled with empty cells only up to a limit.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task MarkdownShortRowsAreNotFilledWithoutLimit()
    {
        var header = $"{string.Concat(Enumerable.Repeat("|h", WideColumns))}|\n{string.Concat(Enumerable.Repeat("|-", WideColumns))}|\n";
        var markdown = header + string.Concat(Enumerable.Repeat("|c|\n", ShortRows));

        var grid = PdfMarkdown.Convert(markdown, null, CancellationToken.None).Blocks.OfType<PdfGrid>().Single();

        await Assert.That(grid.Rows.Count).IsEqualTo(ShortRows + 1);
        await Assert.That(grid.Rows.Sum(static r => r.Cells.Count)).IsLessThan(MostCells);
    }

    /// <summary>Footnotes and link references repeated many times copy only so much.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task MarkdownRepeatsAreNotCopiedWithoutLimit()
    {
        var text = new string('a', LongText);
        var uses = string.Concat(Enumerable.Repeat("x[^n] [r] ", Repeats));
        var markdown = $"{uses}\n\n[^n]: {text}\n[r]: https://example.com/{text}";

        var paragraph = PdfMarkdown.Convert(markdown, null, CancellationToken.None).Blocks.OfType<PdfParagraph>().Single();

        await Assert.That(paragraph.Inlines.OfType<PdfFootnote>().Count()).IsBetween(1, Copies);
        await Assert.That(paragraph.Inlines.OfType<PdfHyperlink>().Count()).IsBetween(1, Copies);
    }

    /// <summary>A drawing that asks to be millions of points tall.</summary>
    private sealed class FarBelow : IPdfComponent
    {
        /// <summary>The height, at which single precision numbers are four points apart.</summary>
        private const float Height = 4e7F;

        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(1F, Height);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => canvas.FillRectangle(new(0F, 0F, 1F, 1F), PdfCanvasColor.Black);
    }
}
