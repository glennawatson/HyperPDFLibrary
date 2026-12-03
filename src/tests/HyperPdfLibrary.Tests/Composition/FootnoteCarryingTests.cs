// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks footnotes too long for their page, which continue at the foot of the pages after it.</summary>
public sealed class FootnoteCarryingTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>The number of lines of a note longer than a page.</summary>
    private const int LongNote = 60;

    /// <summary>The number of lines of a note that takes most of a page.</summary>
    private const int MostOfAPage = 20;

    /// <summary>The number of lines of a note that takes half a page.</summary>
    private const int HalfAPage = 10;

    /// <summary>The number of lines of a short note.</summary>
    private const int ShortNote = 2;

    /// <summary>The text size of a note whose one line is too tall for the room left under other notes.</summary>
    private const float TallSize = 90F;

    /// <summary>The lines of the paragraph whose lines are taller than a page.</summary>
    private const int HugeLines = 3;

    /// <summary>A note longer than several pages continues at the foot of each page until it ends, with every line on a page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LongNotesContinueOverPages()
    {
        var report = await ComposeAsync(Lines("long", LongNote));
        var creator = CompositionKit.CreateCreator(false);
        var pages = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(new PdfRun("Body"), Lines("long", LongNote)))).Pages;
        var lines = pages.SelectMany(CompositionKit.TextOf).Where(static t => t.Text.Contains("long", StringComparison.Ordinal)).ToList();

        await Assert.That(lines.Count).IsEqualTo(LongNote);
        await Assert.That(lines.TrueForAll(static t => t.Y < PageHeight)).IsTrue();

        await Assert.That(report.PageCount).IsGreaterThan(ShortNote);
        await Assert.That(report.Diagnostics.Count(static d => d.Issue == PdfComposeIssue.NoteContinued)).IsEqualTo(1);
    }

    /// <summary>Notes after one that is split wait whole for the next page, and a note too tall for the room left starts on the next page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NotesAfterASplitNoteWait()
    {
        var report = await ComposeAsync(Lines("first", ShortNote), Lines("split", MostOfAPage), Tall("tall"), Lines("last", ShortNote));

        await Assert.That(report.Diagnostics.Where(static d => d.Severity == PdfComposeSeverity.Error)).IsEmpty();
        await Assert.That(report.PageCount).IsGreaterThan(1);
    }

    /// <summary>A note whose first line does not fit under the notes before it moves to the next page whole.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NotesThatCannotStartMoveWhole()
    {
        var report = await ComposeAsync(Lines("most", HalfAPage), Tall("tall"), Tall("taller"));

        await Assert.That(report.Diagnostics.Where(static d => d.Severity == PdfComposeSeverity.Error)).IsEmpty();
        await Assert.That(report.PageCount).IsGreaterThan(1);
    }

    /// <summary>A later line whose note is longer than a page goes to the top of the next page, and its note continues from there.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LaterLinesSplitTheirNotesToo()
    {
        var creator = CompositionKit.CreateCreator(false);
        var paragraph = PdfParagraph.Of(new PdfRun("opening"), PdfLineBreak.Instance, new PdfRun("second"), Lines("long", LongNote));

        var pages = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, paragraph)).Pages;

        await Assert.That(CompositionKit.TextOf(pages[0]).Exists(static t => t.Text == "opening")).IsTrue();
        await Assert.That(CompositionKit.TextOf(pages[1]).Exists(static t => t.Text.StartsWith("second", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>A first line whose note is longer than a page splits its note, and the lines after it follow.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FirstLinesSplitTheirNotesBeforeLaterLines()
    {
        var creator = CompositionKit.CreateCreator(false);
        var paragraph = PdfParagraph.Of(new PdfRun("first"), Lines("long", LongNote), PdfLineBreak.Instance, new PdfRun("closing"));

        var texts = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, paragraph)).Pages.SelectMany(CompositionKit.TextOf).ToList();

        await Assert.That(texts.Count(static t => t.Text.Contains("long", StringComparison.Ordinal))).IsEqualTo(LongNote);
        await Assert.That(texts.Exists(static t => t.Text == "closing")).IsTrue();
    }

    /// <summary>
    /// Lines taller than a page are drawn one to a page, with or without a note, and widow control never takes back a line when
    /// none fits.
    /// </summary>
    /// <param name="withNote">Whether the first line has a footnote.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LinesTallerThanAPageArePlaced(bool withNote)
    {
        var creator = CompositionKit.CreateCreator(false);
        PdfInline[] inlines = withNote ? [new PdfRun("I"), PdfFootnote.Of("note"), new PdfRun(" I I")] : [new PdfRun("I I I")];
        var huge = new PdfParagraph(inlines) { CharacterFormat = new() { Size = PageHeight } };

        var pages = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("before"), huge)).Pages;

        await Assert.That(pages.SelectMany(CompositionKit.TextOf).Count(static t => t.Text == "I")).IsEqualTo(HugeLines);
        await Assert.That(pages.Count).IsGreaterThan(HugeLines);
    }

    /// <summary>A footnote keeps its paragraphs, numbering only the first, and leaves out other blocks with a warning.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NotesHoldOnlyParagraphs()
    {
        var report = await ComposeAsync(new PdfFootnote([new PdfRule(), PdfParagraph.Of("one"), PdfParagraph.Of("two")]));

        await Assert.That(report.Diagnostics.Single().Issue).IsEqualTo(PdfComposeIssue.UnsupportedContent);
    }

    /// <summary>Composes a one-line paragraph with footnotes.</summary>
    /// <param name="notes">The footnotes.</param>
    /// <returns>The report.</returns>
    private static async Task<PdfComposeReport> ComposeAsync(params PdfFootnote[] notes)
    {
        var creator = CompositionKit.CreateCreator(true);
        var paragraph = PdfParagraph.Of([new PdfRun("Body"), .. notes]);
        var (_, report) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, paragraph), null);
        return report;
    }

    /// <summary>Makes a note of many lines.</summary>
    /// <param name="word">The word on each line.</param>
    /// <param name="count">The number of lines.</param>
    /// <returns>The note.</returns>
    private static PdfFootnote Lines(string word, int count)
    {
        var inlines = new List<PdfInline>();
        for (var i = 0; i < count; i++)
        {
            inlines.Add(new PdfRun(word));
            inlines.Add(PdfLineBreak.Instance);
        }

        return new([new PdfParagraph(inlines)]);
    }

    /// <summary>Makes a note of one tall line.</summary>
    /// <param name="word">The word.</param>
    /// <returns>The note.</returns>
    private static PdfFootnote Tall(string word) => new([PdfParagraph.Of(word) with { CharacterFormat = new() { Size = TallSize } }]);
}
