// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks tables of contents and lists of captions, whose page numbers come from later layout passes.</summary>
public sealed class PdfTableOfContentsTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>The level of the sub-heading.</summary>
    private const int SubLevel = 2;

    /// <summary>The page the later heading lands on.</summary>
    private const string LaterPage = "3";

    /// <summary>The contents list headings with the pages they land on, which takes more than one layout pass.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ContentsShowTheirHeadingsPages()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(
            creator,
            PageHeight,
            PdfTableOfContents.ForHeadings("Contents", SubLevel),
            PdfPageBreak.Instance,
            PdfParagraph.Heading(1, "Introduction"),
            PdfPageBreak.Instance,
            PdfParagraph.Heading(SubLevel, "Details"));

        var (pdf, report) = await CompositionKit.WriteAsync(creator, composition, null);
        var contents = await Creation.CreatedFiles.TextOfAsync(pdf, 0);

        await Assert.That(contents).Contains("Introduction");
        await Assert.That(contents).Contains("Details");
        await Assert.That(contents.TrimEnd().EndsWith(LaterPage, StringComparison.Ordinal)).IsTrue();
        await Assert.That(report.Passes).IsGreaterThan(1);
    }

    /// <summary>A list of figures lists only the captions of its kind, numbered in order.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CaptionListsShowOneKind()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(
            creator,
            PageHeight,
            PdfTableOfContents.ForCaptions("Figures", "Figure"),
            PdfCaption.Figure(PdfParagraph.Of("[chart]"), "Sales"),
            PdfCaption.Table(PdfParagraph.Of("[grid]"), "Costs"),
            PdfCaption.Figure(PdfParagraph.Of("[map]"), "Offices"));

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        var text = await Creation.CreatedFiles.TextOfAsync(pdf, 0);

        await Assert.That(text).Contains("Figure 1: Sales");
        await Assert.That(text).Contains("Figure 2: Offices");
        await Assert.That(text).Contains("Table 1: Costs");
        await Assert.That(text.IndexOf("Offices", StringComparison.Ordinal)).IsLessThan(text.IndexOf("[chart]", StringComparison.Ordinal));
    }

    /// <summary>A contents block with nothing to list says so in the report.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EmptyContentsAreReported()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfTableOfContents.ForHeadings("Contents", SubLevel), PdfParagraph.Of("body"));

        var report = PdfComposer.Plan(creator, composition, null, CancellationToken.None);

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.EmptyContents)).IsTrue();
    }
}
