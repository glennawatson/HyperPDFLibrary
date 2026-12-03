// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>The document outline that flow headings add when <see cref="PdfFlowOptions.Outline"/> is set.</summary>
public sealed partial class FlowOutlineTests
{
    /// <summary>The width of the test pages.</summary>
    private const float PageWidth = 300F;

    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The page margin.</summary>
    private const float Margin = 30F;

    /// <summary>A short paragraph's word count.</summary>
    private const int ShortWords = 40;

    /// <summary>A paragraph long enough to push the next heading to a later page.</summary>
    private const int LongWords = 400;

    /// <summary>A paragraph long enough to fill more than two pages.</summary>
    private const int VeryLongWords = 800;

    /// <summary>A second-level heading.</summary>
    private const int SubLevel = 2;

    /// <summary>The number of top-level entries in the nesting test.</summary>
    private const int TopLevelEntries = 2;

    /// <summary>The title of the heading pushed to a later page.</summary>
    private const string Method = "Method";

    /// <summary>The title of the heading moved by repagination.</summary>
    private const string Moved = "Moved";

    /// <summary>Headings nest by level, and each entry jumps to the page and height where its heading landed.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadingsNestAndPointAtTheirPages()
    {
        PdfFlowBlock[] blocks =
        [
            new PdfFlowHeading(1, "Introduction"),
            new PdfFlowParagraph(Words(ShortWords)),
            new PdfFlowHeading(SubLevel, "Scope"),
            new PdfFlowParagraph(Words(LongWords)),
            new PdfFlowHeading(SubLevel, Method),
            new PdfFlowParagraph(Words(ShortWords)),
            new PdfFlowHeading(1, "Results"),
            new PdfFlowParagraph(Words(ShortWords)),
        ];
        var (pdf, outline) = await CreateAsync(blocks, true);

        await Assert.That(outline.Count).IsEqualTo(TopLevelEntries);
        await Assert.That(outline[0].Title).IsEqualTo("Introduction");
        await Assert.That(outline[0].Children.Select(static child => child.Title)).IsEquivalentTo(["Scope", Method]);
        await Assert.That(outline[1].Title).IsEqualTo("Results");

        var method = Destination(outline[0].Children[1]);
        var results = Destination(outline[1]);
        await Assert.That(Destination(outline[0]).PageIndex).IsEqualTo(0);
        await Assert.That(method.PageIndex).IsGreaterThan(0);
        await Assert.That(results.PageIndex > method.PageIndex || (results.PageIndex == method.PageIndex && results.Top < method.Top)).IsTrue();
        await Assert.That(method.Top <= PageHeight - Margin).IsTrue();
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, method.PageIndex)).Contains(Method);
    }

    /// <summary>When earlier content grows, the outline follows the headings to their new pages.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RepaginatedContentMovesEntries()
    {
        var (_, before) = await CreateAsync([new PdfFlowParagraph(Words(ShortWords)), new PdfFlowHeading(1, Moved)], true);
        var (pdf, after) = await CreateAsync([new PdfFlowParagraph(Words(VeryLongWords)), new PdfFlowHeading(1, Moved)], true);

        var moved = Destination(after[0]);
        await Assert.That(Destination(before[0]).PageIndex).IsEqualTo(0);
        await Assert.That(moved.PageIndex).IsGreaterThan(0);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, moved.PageIndex)).Contains(Moved);
    }

    /// <summary>A heading can be left out of the outline or given a different title; without the option there is no outline.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadingsCanBeOmittedOrRetitled()
    {
        PdfFlowBlock[] blocks =
        [
            new PdfFlowHeading(1, "Cover page") { InOutline = false },
            new PdfFlowHeading(1, "1. Executive summary of the quarter") { OutlineTitle = "Summary" },
        ];
        var (_, outline) = await CreateAsync(blocks, true);
        var (_, none) = await CreateAsync(blocks, false);

        await Assert.That(outline.Select(static item => item.Title)).IsEquivalentTo(["Summary"]);
        await Assert.That(none.Count).IsEqualTo(0);
    }

    /// <summary>Lays blocks out and reads the outline back.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <param name="outline">Whether headings add outline entries.</param>
    /// <returns>The document and its outline.</returns>
    private static async Task<(byte[] Pdf, IReadOnlyList<PdfOutlineItem> Outline)> CreateAsync(PdfFlowBlock[] blocks, bool outline)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var options = new PdfFlowOptions(creator.EmbedFont(CreationTestKit.OpenFont())) { PageWidth = PageWidth, PageHeight = PageHeight, Margin = Margin, Outline = outline };
        _ = PdfTextFlow.Add(creator, blocks, options, CancellationToken.None);
        var pdf = creator.ToArray();
        using var page = new RenderTestPage(pdf);
        var items = await PdfDocumentNavigation.GetOutlineAsync(page.Document, CancellationToken.None);
        return (pdf, items);
    }

    /// <summary>Gets an outline entry's destination.</summary>
    /// <param name="item">The entry.</param>
    /// <returns>The destination.</returns>
    /// <exception cref="InvalidOperationException">The entry does not go to a page.</exception>
    private static PdfDestination Destination(PdfOutlineItem item) =>
        item.Action.Value is GoToAction goTo ? goTo.Destination : throw new InvalidOperationException($"{item.Title} does not go to a page.");

    /// <summary>Makes body text of numbered words.</summary>
    /// <param name="count">The number of words.</param>
    /// <returns>The text.</returns>
    private static string Words(int count) => string.Join(' ', Enumerable.Range(0, count).Select(static i => $"word{i:D3}"));
}
