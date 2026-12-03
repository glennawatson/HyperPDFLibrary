// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks placing endnote lists: their title, their notes across pages, and lists inside frames.</summary>
public sealed class PdfEndnoteListTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 200F;

    /// <summary>The number of endnotes in the long list.</summary>
    private const int ManyNotes = 30;

    /// <summary>The number of filler lines that leave a little room at the foot of the first page.</summary>
    private const int FillerLines = 9;

    /// <summary>The number of pages of the moved list's document.</summary>
    private const int TwoPages = 2;

    /// <summary>The words that cite each note.</summary>
    private const string Cited = "Cited";

    /// <summary>The title of the lists.</summary>
    private const string Title = "Notes";

    /// <summary>The name of the style that starts a new page.</summary>
    private const string BreakingStyle = "Breaking";

    /// <summary>A long list of endnotes runs over several pages, and its title moves to the next page with the first note.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LongListsRunOverPages()
    {
        var cited = PdfParagraph.Of([.. Enumerable.Range(0, ManyNotes).SelectMany(static i => new PdfInline[] { new PdfRun($"w{i} "), PdfEndnote.Of($"Note {i}.") })]);

        var pages = Layout(cited, Filler(), new PdfEndnoteList { Title = Title });

        var titlePage = pages.FindIndex(static p => CompositionKit.TextOf(p).Exists(static t => t.Text == Title));
        await Assert.That(pages.Count).IsGreaterThan(titlePage + 1);
        await Assert.That(CompositionKit.TextOf(pages[titlePage]).Count(static t => t.Text.StartsWith("Note", StringComparison.Ordinal))).IsGreaterThan(0);
    }

    /// <summary>A list whose title starts a new page is placed at the top of the next page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TitlesThatStartAPageMoveTheList()
    {
        var creator = CompositionKit.CreateCreator(false);
        var styles = CompositionKit.CreateStyles(creator);
        styles.Add(new(BreakingStyle) { BasedOn = PdfStyleNames.GetHeading(1), Paragraph = new() { PageBreakBefore = true } });
        PdfBlock[] blocks = [PdfParagraph.Of(new PdfRun(Cited), PdfEndnote.Of("Only note.")), new PdfEndnoteList { Title = Title, TitleStyle = BreakingStyle }];
        var composition = new PdfComposition(styles, [new PdfSection(blocks) { Setup = CompositionKit.CreateSetup(PageHeight) }]);

        var pages = CompositionKit.Layout(composition).Pages;

        await Assert.That(pages.Count).IsEqualTo(TwoPages);
        await Assert.That(CompositionKit.TextOf(pages[1])[0].Text).IsEqualTo(Title);
    }

    /// <summary>A list in a frame is placed whole, and an empty list kept with a heading takes no room.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ListsInFramesAndEmptyListsArePlaced()
    {
        var heading = PdfParagraph.Of("Heading") with { Format = new() { KeepWithNext = true } };
        var frame = new PdfFrame([new PdfEndnoteList { Title = Title }]);

        var pages = Layout(PdfParagraph.Of(new PdfRun(Cited), PdfEndnote.Of("Framed note.")), frame, heading, new PdfEndnoteList());

        await Assert.That(pages.Count).IsEqualTo(1);
        await Assert.That(CompositionKit.TextOf(pages[0]).Exists(static t => t.Text.Contains("Framed", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>A paragraph kept with an empty list, or with a list of notes, is measured with the list's start and stays on its page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ParagraphsKeptWithEmptyListsStay()
    {
        var kept = PdfParagraph.Of("kept") with { Format = new() { KeepWithNext = true } };

        var cited = PdfParagraph.Of(new PdfRun("after"), PdfEndnote.Of("a note"));

        var pages = Layout(kept, new PdfEndnoteList(), cited, kept, new PdfEndnoteList());

        await Assert.That(pages.Count).IsEqualTo(1);
    }

    /// <summary>Files given to an endnote list are associated with its structure element.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ListFilesAreAssociated()
    {
        var creator = CompositionKit.CreateCreator(true);
        var data = new PdfAttachmentSpec("notes.txt", "1"u8.ToArray());
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(new PdfRun(Cited), PdfEndnote.Of("A note.")), new PdfEndnoteList { AssociatedFiles = [data] });

        var (pdf, report) = await CompositionKit.WriteAsync(creator, composition, null);

        await Assert.That(report.Diagnostics).IsEmpty();
        await Assert.That(System.Text.Encoding.Latin1.GetString(pdf)).Contains("notes.txt");
    }

    /// <summary>Makes a paragraph that fills most of a page.</summary>
    /// <returns>The paragraph.</returns>
    private static PdfParagraph Filler() => PdfParagraph.Of(string.Join("\n", Enumerable.Range(0, FillerLines).Select(static i => $"line {i}")));

    /// <summary>Lays blocks out on the test pages.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The pages.</returns>
    private static List<PagePlan> Layout(params PdfBlock[] blocks) => CompositionKit.Layout(CompositionKit.Compose(CompositionKit.CreateCreator(false), PageHeight, blocks)).Pages;
}
