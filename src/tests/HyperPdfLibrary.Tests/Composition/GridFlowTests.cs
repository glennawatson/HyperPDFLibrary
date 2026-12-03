// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks how tables break across pages: split rows, repeated headers and footers, group headings and page totals.</summary>
public sealed partial class GridFlowTests
{
    /// <summary>The height of a small page that holds only a few table rows.</summary>
    private const float SmallPage = 200F;

    /// <summary>The number of lines in the cell taller than a page.</summary>
    private const int TallLines = 40;

    /// <summary>The number of rows of the long tables.</summary>
    private const int LongRows = 30;

    /// <summary>The amount every row of the statement adds.</summary>
    private const int Amount = 10;

    /// <summary>The number of rows a spanning cell covers, of groups in the heading test, of rows of the first group, and of filler lines.</summary>
    private const int Two = 2;

    /// <summary>The number of rows of the second group in the keep-together test.</summary>
    private const int SecondGroupRows = 3;

    /// <summary>The height of the graphic taller than a page.</summary>
    private const float HugeGraphic = 500F;

    /// <summary>The width of the graphic taller than a page.</summary>
    private const float GraphicWidth = 50F;

    /// <summary>How far below the bottom margin a baseline may sit, for descenders.</summary>
    private const float Slack = 1F;

    /// <summary>The text of the header cell.</summary>
    private const string HeaderText = "Item";

    /// <summary>The text of the footer cell.</summary>
    private const string FooterText = "Grand total";

    /// <summary>The start of the carried-forward row's text.</summary>
    private const string CarriedText = "Carried forward ";

    /// <summary>The start of the brought-forward row's text.</summary>
    private const string BroughtText = "Brought forward ";

    /// <summary>A row whose one cell holds more lines than a page has room for draws every line once, inside the page, over several pages.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ARowTallerThanAPageIsSplitBetweenLines()
    {
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], [new([new PdfGridCell([PdfParagraph.Of(Lines(TallLines))])])]);

        var pages = CompositionKit.Layout(Compose(grid)).Pages;
        var seen = AllText(pages);

        await Assert.That(pages.Count).IsGreaterThan(Two);
        for (var i = 0; i < TallLines; i++)
        {
            await Assert.That(seen.Count(t => t == Line(i))).IsEqualTo(1);
        }

        foreach (var page in pages)
        {
            foreach (var text in CompositionKit.TextOf(page))
            {
                await Assert.That(text.Y).IsGreaterThanOrEqualTo(CompositionKit.Margin - Slack);
            }
        }
    }

    /// <summary>Every part of a split row is boxed by its cell's borders on its own page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EachPartOfASplitRowHasBorders()
    {
        var spanning = new PdfGridCell([PdfParagraph.Of(Lines(TallLines))]) { RowSpan = Two };
        var rows = new PdfGridRow[] { new([spanning, PdfGridCell.Of("right top")]), PdfGridRow.Of("right below") };
        var grid = new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], rows) { Lines = PdfBorderSide.Solid(1F, PdfCanvasColor.Black) };

        var pages = CompositionKit.Layout(Compose(grid)).Pages;
        var seen = AllText(pages);

        await Assert.That(pages.Count).IsGreaterThan(1);
        await Assert.That(seen).Contains("right top");
        await Assert.That(seen).Contains("right below");
        foreach (var page in pages)
        {
            await Assert.That(page.Commands.OfType<StrokeCommand>().Any()).IsTrue();
        }
    }

    /// <summary>The header rows repeat above the continued part of a split row, and a page never holds only the header.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadersRepeatAboveSplitRows()
    {
        var rows = new PdfGridRow[] { PdfGridRow.Of(HeaderText), new([new PdfGridCell([PdfParagraph.Of(Lines(TallLines))])]) };
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], rows) { HeaderRows = 1 };

        var pages = CompositionKit.Layout(Compose(grid)).Pages;

        foreach (var page in pages)
        {
            var texts = CompositionKit.TextOf(page);
            await Assert.That(texts[0].Text).IsEqualTo(HeaderText);
            await Assert.That(texts.Count).IsGreaterThan(1);
        }
    }

    /// <summary>Content taller than a whole page is drawn once and reported, and the layout ends.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ContentTallerThanAPageIsReported()
    {
        var graphic = new PdfInlineGraphic(new Block(), GraphicWidth, HugeGraphic);
        var cell = new PdfGridCell([new PdfParagraph([graphic]), PdfParagraph.Of("after")]);
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], [new([cell])]);

        var report = PdfComposer.Plan(CompositionKit.CreateCreator(false), Compose(grid), null, CancellationToken.None);

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.OversizedContent)).IsTrue();
        await Assert.That(report.PageCount).IsLessThan(LongRows);
    }

    /// <summary>Footer rows repeat as artifacts below the rows of every page the table breaks on, and once in the structure at its end.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FooterRowsRepeatOnEveryBreak()
    {
        var grid = Statement() with { FooterRows = 1 };

        var pages = CompositionKit.Layout(Compose(grid)).Pages;

        await Assert.That(pages.Count).IsGreaterThan(1);
        for (var p = 0; p < pages.Count; p++)
        {
            var footers = CompositionKit.TextOf(pages[p]).FindAll(static t => t.Text == FooterText);
            await Assert.That(footers.Count).IsEqualTo(1);
            var expected = p == pages.Count - 1 ? PdfArtifactKind.Layout : PdfArtifactKind.Pagination;
            await Assert.That(footers[0].Artifact).IsEqualTo(expected);
        }
    }

    /// <summary>Turning the repeat off draws the footer rows only at the end of the table.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FooterRepeatCanBeTurnedOff()
    {
        var grid = Statement() with { FooterRows = 1, RepeatFooterRows = false };

        var pages = CompositionKit.Layout(Compose(grid)).Pages;

        await Assert.That(AllText(pages).Count(static t => t == FooterText)).IsEqualTo(1);
    }

    /// <summary>The carried-forward row adds up the rows finished so far, and the next page brings the same total forward.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PageTotalsAreCarriedAndBroughtForward()
    {
        var grid = Statement() with
        {
            CarriedForward = static c => PdfGridRow.Of(CarriedText + Total(c)),
            BroughtForward = static c => PdfGridRow.Of(BroughtText + Total(c)),
        };

        var pages = CompositionKit.Layout(Compose(grid)).Pages;
        var finished = 0;
        for (var p = 0; p < pages.Count - 1; p++)
        {
            var texts = CompositionKit.TextOf(pages[p]);
            finished += texts.Count(static t => t.Text.StartsWith("row ", StringComparison.Ordinal));
            var carried = texts.Find(static t => t.Text.StartsWith(CarriedText, StringComparison.Ordinal));
            var brought = CompositionKit.TextOf(pages[p + 1]).Find(static t => t.Text.StartsWith(BroughtText, StringComparison.Ordinal));
            var expected = (finished * Amount).ToString(CultureInfo.InvariantCulture);

            await Assert.That(carried?.Text).IsEqualTo(CarriedText + expected);
            await Assert.That(brought?.Text).IsEqualTo(BroughtText + expected);
        }
    }

    /// <summary>The page row makers are called once to measure and once for each page, not once for each row.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PageRowMakersAreCalledOncePerPage()
    {
        var calls = 0;
        var grid = Statement() with { CarriedForward = _ => Count(ref calls) };

        var pages = CompositionKit.Layout(Compose(grid)).Pages;

        await Assert.That(calls).IsEqualTo(pages.Count);
    }

    /// <summary>A group heading is never the last row of a page, and repeats as an artifact where its group continues.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GroupHeadingsStayWithTheirRowsAndRepeat()
    {
        var rows = new List<PdfGridRow>();
        for (var g = 0; g < Two; g++)
        {
            rows.Add(PdfGridRow.Of($"Group {g}") with { IsGroupHeading = true });
            for (var i = 0; i < LongRows / Two; i++)
            {
                rows.Add(PdfGridRow.Of($"row {g}.{i}"));
            }
        }

        var pages = CompositionKit.Layout(Compose(new PdfGrid([PdfGridColumn.Star(1F)], rows))).Pages;

        foreach (var page in pages)
        {
            var texts = CompositionKit.TextOf(page);
            await Assert.That(texts[^1].Text.StartsWith("Group", StringComparison.Ordinal)).IsFalse();
            await Assert.That(texts[0].Text.StartsWith("Group", StringComparison.Ordinal)).IsTrue();
        }
    }

    /// <summary>A group that fits on a page moves to the next page whole when groups stay together.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GroupsCanStayTogether()
    {
        var rows = new List<PdfGridRow> { PdfGridRow.Of("Opening") with { IsGroupHeading = true } };
        for (var i = 0; i < Two; i++)
        {
            rows.Add(PdfGridRow.Of($"first {i}"));
        }

        rows.Add(PdfGridRow.Of("Second") with { IsGroupHeading = true });
        for (var i = 0; i < SecondGroupRows; i++)
        {
            rows.Add(PdfGridRow.Of($"second {i}"));
        }

        var filler = PdfParagraph.Of(Lines(Two));
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], rows) { KeepGroupsTogether = true };

        var pages = CompositionKit.Layout(Compose(filler, grid)).Pages;
        var second = pages.FindIndex(static p => CompositionKit.TextOf(p).Exists(static t => t.Text == "Second"));

        await Assert.That(second).IsGreaterThan(0);
        await Assert.That(CompositionKit.TextOf(pages[second]).Count(static t => t.Text.StartsWith("second ", StringComparison.Ordinal))).IsEqualTo(SecondGroupRows);
    }

    /// <summary>Counts a call and makes a row that shows the count.</summary>
    /// <param name="calls">The count so far.</param>
    /// <returns>The row.</returns>
    private static PdfGridRow Count(ref int calls)
    {
        calls++;
        return PdfGridRow.Of(calls.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Adds up the statement rows a page context covers.</summary>
    /// <param name="context">The rows.</param>
    /// <returns>The total as text.</returns>
    private static string Total(PdfGridPageContext context) => ((context.EndRowOnPage - context.FirstDataRow) * Amount).ToString(CultureInfo.InvariantCulture);

    /// <summary>Makes a long table of rows with a header and a footer row.</summary>
    /// <returns>The table.</returns>
    private static PdfGrid Statement()
    {
        var rows = new List<PdfGridRow> { PdfGridRow.Of(HeaderText, "Amount") };
        for (var i = 0; i < LongRows; i++)
        {
            rows.Add(PdfGridRow.Of($"row {i}", Amount.ToString(CultureInfo.InvariantCulture)));
        }

        rows.Add(PdfGridRow.Of(FooterText, (LongRows * Amount).ToString(CultureInfo.InvariantCulture)));
        return new([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], rows) { HeaderRows = 1 };
    }

    /// <summary>Gets the text of a line of the tall cell.</summary>
    /// <param name="index">The line.</param>
    /// <returns>The text.</returns>
    private static string Line(int index) => $"line {index}";

    /// <summary>Makes text of numbered lines.</summary>
    /// <param name="count">The number of lines.</param>
    /// <returns>The text.</returns>
    private static string Lines(int count)
    {
        var text = new StringBuilder();
        for (var i = 0; i < count; i++)
        {
            _ = text.Append(i == 0 ? string.Empty : "\n").Append(Line(i));
        }

        return text.ToString();
    }

    /// <summary>Gets the text drawn on every page.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>The text, page by page.</returns>
    private static List<string> AllText(List<PagePlan> pages)
    {
        var texts = new List<string>();
        foreach (var page in pages)
        {
            foreach (var text in CompositionKit.TextOf(page))
            {
                texts.Add(text.Text);
            }
        }

        return texts;
    }

    /// <summary>Makes a composition of one section of small pages.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The composition.</returns>
    private static PdfComposition Compose(params PdfBlock[] blocks)
    {
        var creator = CompositionKit.CreateCreator(false);
        return new(CompositionKit.CreateStyles(creator), [new PdfSection(blocks) { Setup = CompositionKit.CreateSetup(SmallPage) }]);
    }

    /// <summary>A graphic that draws one filled box.</summary>
    private sealed class Block : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(GraphicWidth, HugeGraphic);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => canvas.FillRectangle(new(0F, 0F, GraphicWidth, HugeGraphic), PdfCanvasColor.Black);
    }
}
