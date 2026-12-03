// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks what composing writes on and about whole pages: stationery and page labels.</summary>
public sealed partial class PdfComposerTests
{
    /// <summary>The number of pages of the stationery test.</summary>
    private const int ThreePages = 3;

    /// <summary>The first page has its own stationery, even pages theirs, and every page the foreground, however it is fitted.</summary>
    /// <param name="fit">How the stationery is fitted.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfStationeryFit.Stretch)]
    [Arguments(PdfStationeryFit.ActualSize)]
    [Arguments(PdfStationeryFit.Contain)]
    public async Task StationeryIsChosenForEachPage(PdfStationeryFit fit)
    {
        var creator = CompositionKit.CreateCreator(true);
        using var first = await StationeryAsync("First letterhead");
        using var even = await StationeryAsync("Even letterhead");
        using var other = await StationeryAsync("Other letterhead");
        using var stamp = await StationeryAsync("Stamp");
        var stationery = new PdfStationery
        {
            FirstPageBackground = creator.ImportPageAsForm(first, 0),
            EvenPageBackground = creator.ImportPageAsForm(even, 0),
            Background = creator.ImportPageAsForm(other, 0),
            Foreground = creator.ImportPageAsForm(stamp, 0),
            Fit = fit,
        };
        PdfBlock[] blocks = [PdfParagraph.Of("one"), PdfPageBreak.Instance, PdfParagraph.Of("two"), PdfPageBreak.Instance, PdfParagraph.Of("three")];
        var section = new PdfSection(blocks) { Setup = CompositionKit.CreateSetup(PageHeight), Stationery = stationery };

        var (pdf, _) = await CompositionKit.WriteAsync(creator, new(CompositionKit.CreateStyles(creator), [section]), null);

        await Assert.That(await Creation.CreatedFiles.TextOfAsync(pdf, 0)).Contains("First letterhead");
        await Assert.That(await Creation.CreatedFiles.TextOfAsync(pdf, 1)).Contains("Even letterhead");
        await Assert.That(await Creation.CreatedFiles.TextOfAsync(pdf, ThreePages - 1)).Contains("Other letterhead");
        await Assert.That(await Creation.CreatedFiles.TextOfAsync(pdf, ThreePages - 1)).Contains("Stamp");
    }

    /// <summary>Page labels follow each section's number format, after the pages the document already had.</summary>
    /// <param name="format">The second section's number format.</param>
    /// <param name="expected">The label of the second section's first page.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfNumberFormat.LowerRoman, "i")]
    [Arguments(PdfNumberFormat.UpperRoman, "I")]
    [Arguments(PdfNumberFormat.LowerAlpha, "a")]
    [Arguments(PdfNumberFormat.UpperAlpha, "A")]
    public async Task PageLabelsFollowTheNumberFormat(PdfNumberFormat format, string expected)
    {
        var creator = CompositionKit.CreateCreator(false);
        using (var canvas = creator.BeginPage(CompositionKit.PageWidth, PageHeight))
        {
            _ = canvas.Finish();
        }

        var plain = new PdfSection([PdfParagraph.Of("plain")]) { Setup = CompositionKit.CreateSetup(PageHeight) };
        var formatted = new PdfSection([PdfParagraph.Of("formatted")]) { Setup = CompositionKit.CreateSetup(PageHeight) with { PageNumberFormat = format, StartPageNumber = 1 } };

        var (pdf, _) = await CompositionKit.WriteAsync(creator, new(CompositionKit.CreateStyles(creator), [plain, formatted]), null);
        using var document = PdfDocumentReader.Open(pdf, null);

        await Assert.That(PdfDocumentLabels.GetPageLabel(document, 0)).IsEqualTo("1");
        await Assert.That(PdfDocumentLabels.GetPageLabel(document, TwoPages)).IsEqualTo(expected);
    }

    /// <summary>Sections in the same batch share its part, levels without a name are numbered, and the record level is kept within the depth.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NestedDocumentPartsShareTheirBatch()
    {
        var creator = CompositionKit.CreateCreator(false);
        PdfSection Letter(string batch, string recipient) =>
            new([PdfParagraph.Of(recipient)]) { Setup = CompositionKit.CreateSetup(PageHeight), DocumentPart = new([batch, recipient]), Break = PdfSectionBreak.NextPage };
        var composition = new PdfComposition(CompositionKit.CreateStyles(creator), [Letter("one", "ann"), Letter("one", "bo"), Letter("two", "cy")])
        {
            DocumentPartLevels = ["Batch"],
            DocumentPartRecordLevel = ThreePages,
        };

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        using var document = PdfDocumentReader.Open(pdf, null);
        var parts = PdfDocumentWebCapture.GetDocumentParts(document)!;

        await Assert.That(parts.NodeNames).IsEquivalentTo(["Document", "Batch", "Level2"]);
        await Assert.That(parts.RecordLevel).IsEqualTo(TwoPages);
        await Assert.That(parts.Root!.Children.Length).IsEqualTo(TwoPages);
    }

    /// <summary>A blank page added so a section starts on an odd page shows no header unless the section asks for it.</summary>
    /// <param name="onBlank">Whether the section shows its running content on blank pages.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BlankPagesShowRunningContentOnlyWhenAsked(bool onBlank)
    {
        var creator = CompositionKit.CreateCreator(false);
        var header = PdfRunningContent.Of(PdfParagraph.Of("Header"));
        var first = new PdfSection([PdfParagraph.Of("one")]) { Setup = CompositionKit.CreateSetup(PageHeight), Header = header };
        var second = new PdfSection([PdfParagraph.Of("two")])
        {
            Setup = CompositionKit.CreateSetup(PageHeight),
            Header = header,
            Break = PdfSectionBreak.OddPage,
            RunningContentOnBlankPages = onBlank,
        };

        var (pdf, report) = await CompositionKit.WriteAsync(creator, new(CompositionKit.CreateStyles(creator), [first, second]), null);

        await Assert.That(report.PageCount).IsEqualTo(ThreePages);
        await Assert.That((await Creation.CreatedFiles.TextOfAsync(pdf, 1)).Contains("Header", StringComparison.Ordinal)).IsEqualTo(onBlank);
    }

    /// <summary>A composition without form controls makes no fields.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CompositionsWithoutControlsMakeNoFields()
    {
        var creator = CompositionKit.CreateCreator(false);
        var (pdf, report) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("plain")), null);
        using var document = PdfDocumentReader.Open(pdf, null);

        await Assert.That(PdfComposer.AddFormFields(document, report, CancellationToken.None)).IsEmpty();
    }

    /// <summary>Makes a one-page document of words, to use as stationery.</summary>
    /// <param name="words">The words.</param>
    /// <returns>The document.</returns>
    private static async Task<PdfDocument> StationeryAsync(string words)
    {
        var creator = CompositionKit.CreateCreator(false);
        _ = await PdfComposer.ComposeAsync(creator, CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(words)), null, CancellationToken.None);
        return PdfDocumentReader.Open(creator.ToArray(), null);
    }
}
