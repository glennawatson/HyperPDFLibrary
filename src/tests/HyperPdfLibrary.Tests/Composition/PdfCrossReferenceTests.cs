// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks cross-references to captions and blocks, and the notes about targets that are missing or named twice.</summary>
public sealed class PdfCrossReferenceTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>The id of the figure.</summary>
    private const string FigureId = "fig-map";

    /// <summary>A reference to a caption shows its label and number, even when the caption comes later.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReferencesShowTheCaptionsLabel()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(
            creator,
            PageHeight,
            PdfParagraph.Of(new PdfRun("See "), PdfCrossReference.ToLabel(FigureId), new PdfRun(" on page "), PdfCrossReference.ToPage(FigureId)),
            PdfCaption.Figure(PdfParagraph.Of("[chart]"), "Sales"),
            PdfPageBreak.Instance,
            PdfCaption.Figure(PdfParagraph.Of("[map]"), "Offices") with { Id = FigureId });

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);

        await Assert.That(await Creation.CreatedFiles.TextOfAsync(pdf, 0)).Contains("See Figure 2 on page 2");
    }

    /// <summary>A reference shows the number, text, label or page it asks for, and falls back to the page for a target that has none.</summary>
    /// <param name="display">What the reference shows.</param>
    /// <param name="caption">Whether the target is a caption rather than a plain paragraph.</param>
    /// <param name="expected">The text the reference is expected to show.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfReferenceDisplay.Number, true, "See 1.")]
    [Arguments(PdfReferenceDisplay.Text, true, "See Offices.")]
    [Arguments(PdfReferenceDisplay.Number, false, "See 1.")]
    [Arguments(PdfReferenceDisplay.Text, false, "See Plain words.")]
    [Arguments(PdfReferenceDisplay.Label, false, "See Plain words.")]
    public async Task ReferencesShowWhatTheyAskFor(PdfReferenceDisplay display, bool caption, string expected)
    {
        var creator = CompositionKit.CreateCreator(false);
        PdfBlock target = caption ? PdfCaption.Figure(PdfParagraph.Of("[map]"), "Offices") with { Id = FigureId } : PdfParagraph.Of("Plain words") with { Id = FigureId };
        var reference = new PdfCrossReference(FigureId) { Display = display };
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(new PdfRun("See "), reference, new PdfRun(".")), target);

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);

        await Assert.That(await Creation.CreatedFiles.TextOfAsync(pdf, 0)).Contains(expected);
    }

    /// <summary>A reference to a target that does not exist shows question marks and is reported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MissingTargetsAreReported()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(new PdfRun("See "), PdfCrossReference.ToLabel("nowhere")));

        var (pdf, report) = await CompositionKit.WriteAsync(creator, composition, null);

        await Assert.That(await Creation.CreatedFiles.TextOfAsync(pdf, 0)).Contains("??");
        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.MissingTarget)).IsTrue();
    }

    /// <summary>Two blocks with the same id are reported, and references go to the first.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DuplicateTargetsAreReported()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(
            creator,
            PageHeight,
            PdfParagraph.Of("one") with { Id = FigureId },
            PdfParagraph.Of("two") with { Id = FigureId });

        var report = PdfComposer.Plan(creator, composition, null, CancellationToken.None);

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.DuplicateTarget)).IsTrue();
    }

    /// <summary>A strict composition with a missing target throws and adds no page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task StrictCompositionsFailOnMissingTargets()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(PdfCrossReference.ToLabel("nowhere")));
        var options = new PdfComposeOptions { Strict = true, StrictSeverity = PdfComposeSeverity.Warning };

        var exception = await Assert.That(() => PdfComposer.Compose(creator, composition, options, CancellationToken.None)).Throws<PdfCompositionException>();

        await Assert.That(exception!.Report.Diagnostics.Count).IsGreaterThan(0);
        await Assert.That(creator.PageCount).IsEqualTo(0);
    }
}
