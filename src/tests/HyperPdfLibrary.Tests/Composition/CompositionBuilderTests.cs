// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks rebuilding blocks from a reading structure: quotes, form fields, nested tables, lists, figures and tables split over pages.</summary>
public sealed class CompositionBuilderTests
{
    /// <summary>The text of a header cell.</summary>
    private const string Header = "Head";

    /// <summary>The text of a body cell.</summary>
    private const string Body = "Body";

    /// <summary>The number of columns of a wider table.</summary>
    private const int ThreeColumns = 3;

    /// <summary>The number of blocks or notes some tests expect, and the page after the second.</summary>
    private const int TwoBlocks = 2;

    /// <summary>The number of tables the joining test keeps apart.</summary>
    private const int SeparateTables = 5;

    /// <summary>A quote's paragraphs take the quote style, its headings keep theirs, and a quote without children is one quoted paragraph.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task QuotesTakeTheQuoteStyle()
    {
        var builder = new CompositionBuilder(PdfReconstructionOptions.Default);
        var heading = Node(PdfSemanticRole.Heading, "Title");
        heading.Level = 1;

        builder.Add(Node(PdfSemanticRole.Quote, string.Empty, Node(PdfSemanticRole.Paragraph, "Said."), heading), 0, false, false);
        builder.Add(Node(PdfSemanticRole.Quote, "Alone."), 0, false, false);
        builder.Finish();
        var styles = builder.Blocks.Cast<PdfParagraph>().Select(static p => p.Style!).ToArray();

        await Assert.That(styles).IsEquivalentTo([PdfStyleNames.Quote, PdfStyleNames.GetHeading(1), PdfStyleNames.Quote]);
    }

    /// <summary>Form fields and figures without a fallback are noted and left out, with a figure's description in its note.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FieldsAndFiguresAreNoted()
    {
        var builder = new CompositionBuilder(PdfReconstructionOptions.Default);
        var figure = Node(PdfSemanticRole.Figure, string.Empty);
        figure.InferredAlternateText = "A map";

        builder.Add(Node(PdfSemanticRole.FormField, "Name"), 0, false, false);
        builder.Add(figure, 0, false, false);
        figure.InferredAlternateText = string.Empty;
        builder.Add(figure, 0, false, false);
        builder.Finish();

        await Assert.That(builder.Blocks).IsEmpty();
        await Assert.That(builder.Notes.Count).IsEqualTo(TwoBlocks + 1);
        await Assert.That(builder.Notes[1].Message).Contains("A map");
    }

    /// <summary>A table inside another node becomes a grid of its own, and list items of inline content or nothing become one paragraph.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NestedTablesAndInlineItemsAreRebuilt()
    {
        var builder = new CompositionBuilder(PdfReconstructionOptions.Default);
        var list = Node(PdfSemanticRole.List, string.Empty, Node(PdfSemanticRole.ListItem, "empty"), Node(PdfSemanticRole.ListItem, string.Empty, Node(PdfSemanticRole.Inline, "inline")));
        list.ListNumbering = PdfListNumbering.Decimal;

        builder.Add(Node(PdfSemanticRole.Group, string.Empty, Table(1, Header, Body), Table(1, Body)), 0, false, false);
        builder.Add(list, 0, false, false);
        builder.Finish();

        await Assert.That(builder.Blocks[0]).IsTypeOf<PdfGrid>();
        await Assert.That(builder.Blocks[1]).IsTypeOf<PdfGrid>();
        await Assert.That(((PdfList)builder.Blocks[TwoBlocks]).Kind).IsEqualTo(PdfListKind.Numbered);
        await Assert.That(((PdfList)builder.Blocks[TwoBlocks]).Items.All(static i => i.Blocks.Count == 1)).IsTrue();
    }

    /// <summary>
    /// A table split over pages is joined only when it ends one page and starts the next with the same columns, and the header
    /// rows the next page repeats are dropped.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TablesAreJoinedOnlyAcrossPageEnds()
    {
        var builder = new CompositionBuilder(PdfReconstructionOptions.Default);
        var page = 0;

        // Not last on its page, so the next does not join it.
        AddNext(builder, ref page, Table(1, Header, Body), false, false);
        AddNext(builder, ref page, Table(1, Header, Body), true, true);

        // Not first on its page.
        AddNext(builder, ref page, Table(1, Header, Body), false, true);

        // A page apart.
        page++;
        AddNext(builder, ref page, Table(1, Header, Body), true, true);

        // Another number of columns.
        AddNext(builder, ref page, Table(ThreeColumns, Header, Body), true, true);

        // Joined, with its repeated header row dropped.
        AddNext(builder, ref page, Table(ThreeColumns, Header, Body), true, true);

        // Joined, with only the first of two header rows repeated.
        builder.Add(Table(ThreeColumns, Header), page, true, false);
        builder.Finish();

        var grids = builder.Blocks.Cast<PdfGrid>().ToList();

        await Assert.That(grids.Count).IsEqualTo(SeparateTables);
        await Assert.That(grids[^1].Rows.Count).IsEqualTo(ThreeColumns);
    }

    /// <summary>Tables are kept apart when joining is turned off, and a paragraph with no text does not run on.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TablesStayApartWhenJoiningIsOff()
    {
        var builder = new CompositionBuilder(PdfReconstructionOptions.Default with { JoinTablesAcrossPages = false });

        builder.Add(Table(1, Header, Body), 0, false, true);
        builder.Add(Table(1, Header, Body), 1, true, true);
        builder.Add(Node(PdfSemanticRole.Paragraph, string.Empty), 1, false, true);
        builder.Add(Node(PdfSemanticRole.Paragraph, "Next"), TwoBlocks, true, true);
        builder.Finish();

        await Assert.That(builder.Blocks.OfType<PdfGrid>().Count()).IsEqualTo(TwoBlocks);
        await Assert.That(builder.Blocks.OfType<PdfParagraph>().Count()).IsEqualTo(TwoBlocks);
    }

    /// <summary>Adds a table on a page and moves to the next page.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="page">The page, moved on by one.</param>
    /// <param name="table">The table.</param>
    /// <param name="first">Whether the table is first on its page.</param>
    /// <param name="last">Whether the table is last on its page.</param>
    private static void AddNext(CompositionBuilder builder, ref int page, PdfSemanticNode table, bool first, bool last)
    {
        builder.Add(table, page, first, last);
        page++;
    }

    /// <summary>Makes a table whose rows are a header row of header cells and body rows of plain cells.</summary>
    /// <param name="columns">The number of columns.</param>
    /// <param name="rows">The text of each row's cells: the first row is the header.</param>
    /// <returns>The table.</returns>
    private static PdfSemanticNode Table(int columns, params string[] rows)
    {
        var table = Node(PdfSemanticRole.Table, string.Empty);
        for (var r = 0; r < rows.Length; r++)
        {
            var row = Node(PdfSemanticRole.TableRow, string.Empty);
            for (var c = 0; c < columns; c++)
            {
                var cell = Node(r == 0 ? PdfSemanticRole.TableHeaderCell : PdfSemanticRole.TableCell, rows[r]);
                cell.Row = r;
                cell.Column = c;
                row.Add(cell);
            }

            table.Add(row);
        }

        return table;
    }

    /// <summary>Makes a node.</summary>
    /// <param name="role">What it is.</param>
    /// <param name="text">Its text.</param>
    /// <param name="children">Its children.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Node(PdfSemanticRole role, string text, params PdfSemanticNode[] children)
    {
        var node = new PdfSemanticNode(role, PdfNodeOrigin.Tagged, 0) { Text = text };
        foreach (var child in children)
        {
            node.Add(child);
        }

        return node;
    }
}
