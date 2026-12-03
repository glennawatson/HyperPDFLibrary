// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks columns, column breaks, spanning blocks, balancing and section breaks.</summary>
public sealed class PdfColumnsTests
{
    /// <summary>The height of a page tall enough for every test's text.</summary>
    private const float PageHeight = 400F;

    /// <summary>The number of columns.</summary>
    private const int TwoColumns = 2;

    /// <summary>The number of short paragraphs in the balance test.</summary>
    private const int ShortParagraphs = 6;

    /// <summary>How far apart the bottoms of balanced columns may be.</summary>
    private const float BalanceTolerance = 20F;

    /// <summary>How many times wider the second column is than the first in the rebreak test.</summary>
    private const float NarrowToWide = 3F;

    /// <summary>The number of words of the paragraph that fills a narrow column.</summary>
    private const int ManyWords = 200;

    /// <summary>The text of the right column.</summary>
    private const string Right = "right";

    /// <summary>A column break moves the text after it to the top of the next column.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ColumnBreaksStartTheNextColumn()
    {
        var section = Section(PdfColumns.Of(TwoColumns), PdfParagraph.Of("left"), PdfColumnBreak.Instance, PdfParagraph.Of(Right));

        var texts = CompositionKit.TextOf(Layout(section).Pages[0]);
        var left = texts.Find(static t => t.Text == "left")!;
        var right = texts.Find(static t => t.Text == Right)!;

        await Assert.That(right.X).IsGreaterThan(left.X + (CompositionKit.PageWidth / (TwoColumns * TwoColumns)));
        await Assert.That(right.Y).IsEqualTo(left.Y);
    }

    /// <summary>A block that spans the columns is as wide as the text area and sits above the columns after it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SpanningBlocksCrossTheColumns()
    {
        var title = PdfParagraph.Of("Wide title") with { SpanColumns = true };
        var section = Section(PdfColumns.Of(TwoColumns), title, PdfParagraph.Of("body"));

        var texts = CompositionKit.TextOf(Layout(section).Pages[0]);

        await Assert.That(texts[0].Text).IsEqualTo("Wide title");
        await Assert.That(texts.Find(static t => t.Text == "body")!.Y).IsLessThan(texts[0].Y);
    }

    /// <summary>Balanced columns end at about the same height.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BalancedColumnsEndTogether()
    {
        var blocks = new List<PdfBlock>();
        for (var i = 0; i < ShortParagraphs; i++)
        {
            blocks.Add(PdfParagraph.Of($"para {i}"));
        }

        var section = Section(PdfColumns.Of(TwoColumns) with { Balance = true }, [.. blocks]);
        var texts = CompositionKit.TextOf(Layout(section).Pages[0]);
        const float middle = CompositionKit.Margin + ((CompositionKit.PageWidth - (CompositionKit.Margin * TwoColumns)) / TwoColumns);
        var leftLow = texts.FindAll(static t => t.X < middle).Min(static t => t.Y);
        var rightLow = texts.FindAll(static t => t.X >= middle).Min(static t => t.Y);

        await Assert.That(MathF.Abs(leftLow - rightLow)).IsLessThan(BalanceTolerance);
    }

    /// <summary>A section that starts on an odd page leaves a blank page after a first section of one page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OddPageBreaksLeaveABlankPage()
    {
        var creator = CompositionKit.CreateCreator(false);
        var first = new PdfSection([PdfParagraph.Of("one")]) { Setup = CompositionKit.CreateSetup(PageHeight) };
        var second = new PdfSection([PdfParagraph.Of("two")]) { Setup = CompositionKit.CreateSetup(PageHeight), Break = PdfSectionBreak.OddPage };
        var composition = new PdfComposition(CompositionKit.CreateStyles(creator), [first, second]);

        var layout = CompositionKit.Layout(composition);

        await Assert.That(layout.Pages.Count).IsEqualTo(TwoColumns + 1);
        await Assert.That(CompositionKit.TextOf(layout.Pages[1]).Count).IsEqualTo(0);
        await Assert.That(CompositionKit.TextOf(layout.Pages[TwoColumns])[0].Text).IsEqualTo("two");
    }

    /// <summary>A continuous section break keeps the next section on the same page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ContinuousBreaksShareThePage()
    {
        var creator = CompositionKit.CreateCreator(false);
        var first = new PdfSection([PdfParagraph.Of("one")]) { Setup = CompositionKit.CreateSetup(PageHeight) };
        var second = new PdfSection([PdfParagraph.Of("two")]) { Setup = CompositionKit.CreateSetup(PageHeight), Break = PdfSectionBreak.Continuous };

        var layout = CompositionKit.Layout(new(CompositionKit.CreateStyles(creator), [first, second]));

        await Assert.That(layout.Pages.Count).IsEqualTo(1);
    }

    /// <summary>A rule is drawn between the columns that have text, and none for a band of columns left empty.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RulesAreDrawnBetweenFilledColumns()
    {
        var columns = PdfColumns.Of(TwoColumns) with { Rule = PdfBorderSide.Solid(1F, HyperPdfLibrary.Creation.PdfCanvasColor.Black) };
        var kept = PdfParagraph.Of("kept") with { Format = new() { KeepWithNext = true } };
        var filled = Section(columns, PdfParagraph.Of("left"), kept, PdfColumnBreak.Instance, PdfParagraph.Of(Right));
        var empty = Section(columns, PdfPageBreak.Instance, PdfParagraph.Of("after"));

        var rules = Layout(filled).Pages[0].Commands.OfType<StrokeCommand>().Count();
        var emptyRules = Layout(empty).Pages[0].Commands.OfType<StrokeCommand>().Count();

        await Assert.That(rules).IsEqualTo(1);
        await Assert.That(emptyRules).IsEqualTo(0);
    }

    /// <summary>Column widths of the wrong count, not above zero or not finite give equal columns, with a warning.</summary>
    /// <param name="widths">The widths.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(new[] { 1F })]
    [Arguments(new[] { 1F, 0F })]
    [Arguments(new[] { 1F, float.PositiveInfinity })]
    public async Task BadColumnWidthsGiveEqualColumns(float[] widths)
    {
        var creator = CompositionKit.CreateCreator(false);
        var section = Section(PdfColumns.Of(TwoColumns) with { Widths = widths }, PdfParagraph.Of("text"));

        var report = PdfComposer.Plan(creator, new(CompositionKit.CreateStyles(creator), [section]), null, CancellationToken.None);

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.InvalidGeometry)).IsTrue();
    }

    /// <summary>Columns whose gap leaves no room are laid out as one column, with a warning.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ColumnsThatDoNotFitBecomeOne()
    {
        var section = Section(PdfColumns.Of(TwoColumns) with { Gap = PageHeight }, PdfParagraph.Of("alone"));

        var texts = CompositionKit.TextOf(Layout(section).Pages[0]);

        await Assert.That(texts[0].X).IsEqualTo(CompositionKit.Margin);
    }

    /// <summary>A paragraph that runs from a narrow column into a wide one is broken again to the wide column's width.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TextIsBrokenAgainForAWiderColumn()
    {
        var words = string.Join(" ", Enumerable.Repeat("word", ManyWords));
        var section = Section(PdfColumns.Of(TwoColumns) with { Widths = [1F, NarrowToWide] }, PdfParagraph.Of(words));

        var texts = CompositionKit.TextOf(Layout(section).Pages[0]);
        const float middle = CompositionKit.Margin + ((CompositionKit.PageWidth - (CompositionKit.Margin * TwoColumns)) / (NarrowToWide + 1F));
        var narrow = texts.FindAll(static t => t.X < middle).Max(static t => t.Text.Length);
        var wide = texts.FindAll(static t => t.X >= middle).Max(static t => t.Text.Length);

        await Assert.That(wide).IsGreaterThan(narrow);
    }

    /// <summary>Makes a section with columns.</summary>
    /// <param name="columns">The columns.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The section.</returns>
    private static PdfSection Section(PdfColumns columns, params PdfBlock[] blocks) => new(blocks) { Setup = CompositionKit.CreateSetup(PageHeight), Columns = columns };

    /// <summary>Lays a section out in as many passes as balancing takes.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The layout of the last pass.</returns>
    private static DocumentLayout Layout(PdfSection section)
    {
        var creator = CompositionKit.CreateCreator(false);
        return LayoutPasses.Run(new(CompositionKit.CreateStyles(creator), [section]), PdfComposeOptions.Default, false, CancellationToken.None).Layout;
    }
}
