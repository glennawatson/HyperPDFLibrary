// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks where tables are placed: their width and alignment, empty tables, kept paragraphs, failing page rows, tall headers and tall rows.</summary>
public sealed partial class GridFlowTests
{
    /// <summary>The width of a narrow table.</summary>
    private const float NarrowTable = 100F;

    /// <summary>The most filler lines tried before a tall row.</summary>
    private const int MostFillerLines = 8;

    /// <summary>Gets the numbers of filler lines to try before a tall row.</summary>
    /// <returns>The numbers.</returns>
    public static IEnumerable<int> FillerCounts() => Enumerable.Range(1, MostFillerLines);

    /// <summary>A narrow table sits where its alignment puts it in the column.</summary>
    /// <param name="alignment">The table's alignment.</param>
    /// <param name="shift">How far its left edge moves, as a share of the spare width.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfTextAlignment.Left, 0F)]
    [Arguments(PdfTextAlignment.Center, 0.5F)]
    [Arguments(PdfTextAlignment.Right, 1F)]
    public async Task NarrowTablesAreAligned(PdfTextAlignment alignment, float shift)
    {
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], [PdfGridRow.Of(HeaderText)]) { Width = NarrowTable, Alignment = alignment };
        var plain = new PdfGrid([PdfGridColumn.Star(1F)], [PdfGridRow.Of(HeaderText)]) { Width = NarrowTable };
        const float spare = CompositionKit.PageWidth - (Two * CompositionKit.Margin) - NarrowTable;

        var left = CompositionKit.TextOf(CompositionKit.Layout(Compose(grid)).Pages[0])[0].X;
        var start = CompositionKit.TextOf(CompositionKit.Layout(Compose(plain)).Pages[0])[0].X;

        await Assert.That(left - start).IsEqualTo(spare * shift).Within(Slack);
    }

    /// <summary>A table with no rows draws nothing, even after a paragraph kept with it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EmptyTablesDrawNothing()
    {
        var kept = PdfParagraph.Of("kept") with { Format = new() { KeepWithNext = true } };

        var pages = CompositionKit.Layout(Compose(kept, new PdfGrid([PdfGridColumn.Star(1F)], []))).Pages;

        await Assert.That(AllText(pages)).IsEquivalentTo(["kept"]);
    }

    /// <summary>A paragraph kept with a table that does not fit below it moves to the next page with the table's header.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ParagraphsStayWithTheTableAfterThem()
    {
        var kept = PdfParagraph.Of("kept") with { Format = new() { KeepWithNext = true } };
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], [PdfGridRow.Of(HeaderText), PdfGridRow.Of(Lines(TallLines / Two))]) { HeaderRows = 1 };

        var pages = CompositionKit.Layout(Compose(PdfParagraph.Of(Lines(MostFillerLines)), kept, grid)).Pages;
        var page = pages.FindIndex(static p => CompositionKit.TextOf(p).Exists(static t => t.Text == "kept"));

        await Assert.That(page).IsGreaterThan(0);
        await Assert.That(CompositionKit.TextOf(pages[page]).Exists(static t => t.Text == HeaderText)).IsTrue();
    }

    /// <summary>A page row maker that throws is reported, and the table is drawn without the row.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FailingPageRowMakersAreReported()
    {
        var grid = Statement() with { CarriedForward = static _ => throw new InvalidOperationException("no total") };
        var creator = CompositionKit.CreateCreator(false);
        var composition = new PdfComposition(CompositionKit.CreateStyles(creator), [new PdfSection([grid]) { Setup = CompositionKit.CreateSetup(SmallPage) }]);

        var report = PdfComposer.Plan(creator, composition, null, CancellationToken.None);

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.ComponentFailed)).IsTrue();
    }

    /// <summary>A header row taller than a page is split over pages like any other row, and is not repeated.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeaderRowsTallerThanAPageAreSplit()
    {
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], [PdfGridRow.Of(Lines(TallLines)), PdfGridRow.Of("body")]) { HeaderRows = 1, FooterRows = 1 };

        var texts = AllText(CompositionKit.Layout(Compose(grid)).Pages);

        await Assert.That(texts.Count(static t => t.StartsWith("line ", StringComparison.Ordinal))).IsEqualTo(TallLines);
        await Assert.That(texts.Count(static t => t == "body")).IsEqualTo(1);
    }

    /// <summary>A row taller than a page starts on the next page when no line of it fits below what comes first, and every line is drawn once.</summary>
    /// <param name="filler">The lines of the paragraph before the table.</param>
    /// <returns>A task.</returns>
    [Test]
    [MethodDataSource(nameof(FillerCounts))]
    public async Task TallRowsStartWhereALineFits(int filler)
    {
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], [PdfGridRow.Of(Lines(TallLines))]);

        var texts = AllText(CompositionKit.Layout(Compose(PdfParagraph.Of(Lines(filler)), grid)).Pages);

        await Assert.That(texts.Count(static t => t.StartsWith("line ", StringComparison.Ordinal))).IsEqualTo(TallLines + filler);
    }

    /// <summary>A group taller than a page is split over pages even when groups stay together.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GroupsTallerThanAPageAreSplit()
    {
        var rows = new List<PdfGridRow> { PdfGridRow.Of("Opening") with { IsGroupHeading = true } };
        for (var i = 0; i < LongRows; i++)
        {
            rows.Add(PdfGridRow.Of($"row {i}"));
        }

        var grid = new PdfGrid([PdfGridColumn.Star(1F)], rows) { KeepGroupsTogether = true };

        var texts = AllText(CompositionKit.Layout(Compose(PdfParagraph.Of("before"), grid)).Pages);

        await Assert.That(texts.Count(static t => t.StartsWith("row ", StringComparison.Ordinal))).IsEqualTo(LongRows);
    }
}
