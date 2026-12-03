// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Outline entries that <see cref="PdfFlowBookmark"/> adds for custom section layouts such as tables.</summary>
public sealed partial class FlowOutlineTests
{
    /// <summary>The title of the bookmarked table section.</summary>
    private const string TableSection = "Results table";

    /// <summary>A level deeper than any entry before it.</summary>
    private const int DeepLevel = 5;

    /// <summary>A paragraph that fills most of the first page.</summary>
    private const int NearlyFullWords = 90;

    /// <summary>The rows of a table too tall to fit below that paragraph.</summary>
    private const int TallTableRows = 6;

    /// <summary>A bookmark names a table section in the outline, even without <see cref="PdfFlowOptions.Outline"/>, and headings after it nest under it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BookmarkNamesATableAndHeadingsNestUnderIt()
    {
        PdfFlowBlock[] blocks =
        [
            new PdfFlowBookmark(1, TableSection),
            SectionTable(1),
            new PdfFlowHeading(SubLevel, "Notes"),
            new PdfFlowParagraph(Words(ShortWords)),
        ];
        var (_, withoutOption) = await CreateAsync(blocks, false);
        var (_, withOption) = await CreateAsync(blocks, true);

        await Assert.That(withoutOption.Select(static item => item.Title)).IsEquivalentTo([TableSection]);
        await Assert.That(withOption.Count).IsEqualTo(1);
        await Assert.That(withOption[0].Title).IsEqualTo(TableSection);
        await Assert.That(withOption[0].Children.Select(static child => child.Title)).IsEquivalentTo(["Notes"]);
        await Assert.That(Destination(withOption[0]).PageIndex).IsEqualTo(0);
        await Assert.That(Destination(withOption[0]).Top).IsEqualTo(PageHeight - Margin);
    }

    /// <summary>A bookmark's level is kept in order: the first entry is level 1, and later ones are at most one level deeper.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BookmarkLevelsStayInOrder()
    {
        PdfFlowBlock[] blocks =
        [
            new PdfFlowParagraph(Words(ShortWords)),
            new PdfFlowBookmark(DeepLevel, "First"),
            SectionTable(1),
            new PdfFlowBookmark(DeepLevel, "Second"),
            SectionTable(1),
        ];
        var (_, outline) = await CreateAsync(blocks, false);

        await Assert.That(outline.Count).IsEqualTo(1);
        await Assert.That(outline[0].Title).IsEqualTo("First");
        await Assert.That(outline[0].Children.Select(static child => child.Title)).IsEquivalentTo(["Second"]);
        await Assert.That(Destination(outline[0]).Top < PageHeight - Margin).IsTrue();
    }

    /// <summary>A bookmark stays with its table: when the table moves to the next page, the entry goes with it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BookmarkMovesWithItsTable()
    {
        PdfFlowBlock[] blocks =
        [
            new PdfFlowParagraph(Words(NearlyFullWords)),
            new PdfFlowBookmark(1, TableSection),
            SectionTable(TallTableRows) with { HeaderRows = TallTableRows },
        ];
        var (pdf, outline) = await CreateAsync(blocks, false);
        var destination = Destination(outline[0]);

        await Assert.That(destination.PageIndex).IsEqualTo(1);
        await Assert.That(destination.Top).IsEqualTo(PageHeight - Margin);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 1)).Contains("Row 0");
    }

    /// <summary>A bookmark between a heading and its table keeps the heading, bookmark and table together.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BookmarkInsideAKeptChainAddsNoSpace()
    {
        PdfFlowBlock[] blocks =
        [
            new PdfFlowParagraph(Words(ShortWords)),
            new PdfFlowHeading(1, "Heading"),
            new PdfFlowBookmark(SubLevel, TableSection),
            SectionTable(1),
        ];
        var (_, outline) = await CreateAsync(blocks, true);

        await Assert.That(outline[0].Title).IsEqualTo("Heading");
        await Assert.That(outline[0].Children.Select(static child => child.Title)).IsEquivalentTo([TableSection]);
        await Assert.That(Destination(outline[0].Children[0]).PageIndex).IsEqualTo(0);
    }

    /// <summary>A bookmark without a title is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BookmarkNeedsATitle()
    {
        PdfFlowBlock[] blocks = [new PdfFlowBookmark(1, null!) { KeepWithNext = false }];

        await Assert.That(() => CreateAsync(blocks, false)).Throws<ArgumentNullException>();
    }

    /// <summary>Makes a table styled as a section header, with data rows below it.</summary>
    /// <param name="rows">The number of data rows.</param>
    /// <returns>The table.</returns>
    private static PdfFlowTable SectionTable(int rows)
    {
        var tableRows = new List<PdfTableRow> { PdfTableRow.FromText(TableSection) };
        tableRows.AddRange(Enumerable.Range(0, rows).Select(static i => PdfTableRow.FromText($"Row {i}")));
        return new(tableRows) { HeaderRows = 1 };
    }
}
