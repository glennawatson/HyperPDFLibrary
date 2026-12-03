// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks how sections start: continuing on the page, on a new page, on an odd or even page, and with numbering started again.</summary>
public sealed class DocumentLayoutTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>A size different from every size of the test page setup.</summary>
    private const float Changed = 50F;

    /// <summary>The number a section's pages start from.</summary>
    private const int StartNumber = 5;

    /// <summary>The number of pages of a two-page section.</summary>
    private const int TwoPages = 2;

    /// <summary>A continuous section that changes the paper or side margins starts on a new page instead, with a note.</summary>
    /// <param name="change">What the second section changes.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("width")]
    [Arguments("height")]
    [Arguments("left")]
    [Arguments("right")]
    [Arguments("gutter")]
    [Arguments("mirror")]
    public async Task ContinuousSectionsThatChangeThePageStartANewOne(string change)
    {
        var setup = CompositionKit.CreateSetup(PageHeight);
        var changed = change switch
        {
            "width" => setup with { Size = new(CompositionKit.PageWidth + Changed, PageHeight) },
            "height" => setup with { Size = new(CompositionKit.PageWidth, PageHeight + Changed) },
            "left" => setup with { MarginLeft = Changed },
            "right" => setup with { MarginRight = Changed },
            "gutter" => setup with { Gutter = Changed },
            _ => setup with { MirrorMargins = true },
        };
        var first = new PdfSection([PdfParagraph.Of("one")]) { Setup = setup };
        var second = new PdfSection([PdfParagraph.Of("two")]) { Setup = changed, Break = PdfSectionBreak.Continuous };

        var report = Plan(first, second);

        await Assert.That(report.PageCount).IsEqualTo(TwoPages);
        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.SectionBreakChanged)).IsTrue();
    }

    /// <summary>A continuous section can start its page numbers again on the page it shares.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ContinuousSectionsCanRestartPageNumbers()
    {
        var setup = CompositionKit.CreateSetup(PageHeight);
        var first = new PdfSection([PdfParagraph.Of("one")]) { Setup = setup };
        var second = new PdfSection([PdfParagraph.Of(new PdfRun("page "), PdfField.PageNumber)]) { Setup = setup with { StartPageNumber = StartNumber }, Break = PdfSectionBreak.Continuous };
        var layout = CompositionKit.Layout(new(CompositionKit.CreateStyles(CompositionKit.CreateCreator(false)), [first, second]));

        await Assert.That(layout.Pages.Count).IsEqualTo(1);
        await Assert.That(CompositionKit.TextOf(layout.Pages[0]).Exists(static t => t.Text.Contains("5", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>A section that starts on an even page adds a blank page only when the next page would be odd.</summary>
    /// <param name="firstPages">The pages of the first section.</param>
    /// <param name="expected">The pages of the document.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(1, 2)]
    [Arguments(2, 4)]
    public async Task EvenPageSectionsStartOnEvenPages(int firstPages, int expected)
    {
        var setup = CompositionKit.CreateSetup(PageHeight);
        PdfBlock[] blocks = firstPages == 1 ? [PdfParagraph.Of("one")] : [PdfParagraph.Of("one"), PdfPageBreak.Instance, PdfParagraph.Of("two")];
        var first = new PdfSection(blocks) { Setup = setup };
        var second = new PdfSection([PdfParagraph.Of("even")]) { Setup = setup, Break = PdfSectionBreak.EvenPage };

        await Assert.That(Plan(first, second).PageCount).IsEqualTo(expected);
    }

    /// <summary>Endnotes numbered again in a section start from 1.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EndnoteNumbersCanStartAgain()
    {
        var setup = CompositionKit.CreateSetup(PageHeight);
        var first = new PdfSection([PdfParagraph.Of(new PdfRun("a"), PdfEndnote.Of("first note"))]) { Setup = setup };
        var second = new PdfSection([PdfParagraph.Of(new PdfRun("b"), PdfEndnote.Of("second note"))]) { Setup = setup, RestartEndnotes = true };

        var report = Plan(first, second);

        await Assert.That(report.Diagnostics).IsEmpty();
    }

    /// <summary>Margins that leave no room for text are reported as an error.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MarginsThatLeaveNoRoomAreErrors()
    {
        var setup = CompositionKit.CreateSetup(PageHeight) with { MarginLeft = CompositionKit.PageWidth, MarginRight = CompositionKit.PageWidth };

        var report = Plan(new PdfSection([]) { Setup = setup });

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.InvalidGeometry)).IsTrue();
    }

    /// <summary>Captions numbered by section start from 1 in each section.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CaptionsCanBeNumberedBySection()
    {
        var setup = CompositionKit.CreateSetup(PageHeight);
        var caption = PdfCaption.Figure(PdfParagraph.Of("[chart]"), "Sales") with { NumberBySection = true };
        var layout = CompositionKit.Layout(new(CompositionKit.CreateStyles(CompositionKit.CreateCreator(false)), [new([caption]) { Setup = setup }, new([caption]) { Setup = setup }]));

        var labels = layout.Pages.SelectMany(CompositionKit.TextOf).Count(static t => t.Text.StartsWith("Figure 1", StringComparison.Ordinal));

        await Assert.That(labels).IsEqualTo(TwoPages);
    }

    /// <summary>Plans a document of sections.</summary>
    /// <param name="sections">The sections.</param>
    /// <returns>The report.</returns>
    private static PdfComposeReport Plan(params PdfSection[] sections)
    {
        var creator = CompositionKit.CreateCreator(false);
        return PdfComposer.Plan(creator, new(CompositionKit.CreateStyles(creator), sections), null, CancellationToken.None);
    }
}
