// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the plan and the written pages against the same generated blocks, links and running content.</summary>
public sealed class PdfComposerFuzzTests
{
    /// <summary>The page height in points.</summary>
    private const int Height = 360;

    /// <summary>The number of layout combinations to write.</summary>
    private const int Samples = 8;

    /// <summary>Planning does not consume content, and composed pages retain the generated words in document order.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task PlannedPagesMatchRenderedContent(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).SampleAsync(
            async (tagged, numbered, suffix) =>
            {
                var creator = CompositionKit.CreateCreator(tagged);
                var title = $"Chapter{suffix:X2}";
                var target = $"Target{suffix:X2}";
                var section = new PdfSection(
                [
                    PdfParagraph.Heading(1, title) with { Id = title },
                    PdfParagraph.Of(new PdfBookmark(target), new PdfRun("Body"), PdfFootnote.Of("Footnote")),
                    numbered ? PdfList.Numbering("Apple", "Pear") : PdfList.Bulleted("Apple", "Pear"),
                    new PdfGrid([PdfGridColumn.Star(1)], [new([PdfGridCell.Of("Fruit")]), new([PdfGridCell.Of("Orange")])]) { HeaderRows = 1 },
                    new PdfRule(),
                    PdfPageBreak.Instance,
                    PdfParagraph.Of(PdfHyperlink.To(PdfLinkTarget.ToBookmark(target), target)),
                ])
                { Setup = CompositionKit.CreateSetup(Height), Footer = PdfRunningContent.Of(PdfParagraph.Of(new PdfRun("Page "), PdfField.PageNumber, new PdfRun(" of "), PdfField.PageCount)) };
                var composition = new PdfComposition(CompositionKit.CreateStyles(creator), [section]) { Title = title };
                var options = PdfComposeOptions.Default with { CaptureLayout = true };
                var plan = PdfComposer.Plan(creator, composition, options, cancellationToken);
                var report = await PdfComposer.ComposeAsync(creator, composition, options, cancellationToken);
                using var read = PdfDocumentReader.Open(creator.ToArray(), null);
                await Assert.That(report.PageCount).IsEqualTo(plan.PageCount);
                await Assert.That(read.PageCount).IsEqualTo(report.PageCount);
                await Assert.That(report.FindBlock(title)).IsNotNull();
                await Assert.That(report.FindBlock("Absent")).IsNull();
                await Assert.That(PdfDocumentText.GetTextPage(read, 0).Text).Contains(title);
                await Assert.That(PdfDocumentText.GetTextPage(read, read.PageCount - 1).Text).Contains(target);
                await Assert.That(PdfComposer.AddFormFields(read, report, cancellationToken)).IsEmpty();
            },
            iter: Samples);
}
