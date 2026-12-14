// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that styled flow blocks survive pagination and can be read from the written pages.</summary>
public sealed class PdfTextFlowFuzzTests
{
    /// <summary>The width and height of the generated pages.</summary>
    private const int PageSize = 300;

    /// <summary>The margin around the flow.</summary>
    private const int Margin = 24;

    /// <summary>The number of generated layout combinations.</summary>
    private const int Samples = 12;

    /// <summary>The generated title, table cells and final paragraph are preserved regardless of alignment and decorations.</summary>
    /// <param name="cancellationToken">Cancels layout and saving.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task TaggedAndUntaggedFlowKeepTheirText(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Byte, Gen.Enum<PdfTableAlignment>(), Gen.Enum<PdfCodeOverflow>()).SampleAsync(
            async (tagged, suffix, alignment, overflow) =>
            {
                var creator = CompositionKit.CreateCreator(tagged);
                var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
                var color = PdfRgbColor.FromRgb24(suffix);
                var image = creator.AddRaster(new(PdfRasterFormat.Gray8, 1, 1, new byte[] { suffix }), PdfImageOptions.Default, cancellationToken);
                var illustration = new PdfFlowImage(image, "Gray sample", Margin) { Alignment = alignment };
                var table = new PdfFlowTable(
                [
                    PdfTableRow.FromText("Sample", "Value"),
                    new([new PdfTableCell(illustration, "Gray"), PdfTableCell.FromRuns(new("First"), new(" cell") { Color = color })]),
                    new([new PdfTableCell(new PdfFlowCodeBlock("code") { Overflow = overflow }), new PdfTableCell("Last cell")]),
                ]).WithStyle(PdfFlowTableStyle.Report, cancellationToken);
                var band = PdfPageBand.Of(new PdfPageBandText($"Page {PdfPageBandText.PageField} of {PdfPageBandText.PagesField}"));
                var template = new PdfPageTemplate
                {
                    Footer = band, EvenPageFooter = band, DifferentOddAndEven = true, Watermark = PdfWatermark.FromText("Proof"),
                    Background = new() { Color = PdfRgbColor.White, Bands = [new(PdfPageEdge.Left, 1, color)] },
                };
                var settings = new PdfFlowOptions(font) { PageHeight = PageSize, PageWidth = PageSize, Margin = Margin, Outline = true, BodyAlignment = alignment, PageTemplate = template };
                var title = $"Heading{suffix:X2}";
                var last = $"End{suffix:X2}";
                PdfFlowBlock[] blocks =
                [
                    new PdfFlowHeading(1, title) { Badge = new("New", color) }, new PdfFlowBookmark(1, "Details"),
                    new PdfFlowParagraph("Measurement"), table, new PdfFlowRule { Alignment = alignment, Color = color }, new PdfFlowPageBreak(),
                    new PdfFlowCodeBlock("a\tb\nsecond") { Overflow = overflow }, new PdfFlowParagraph(last),
                ];
                var count = PdfTextFlow.Add(creator, blocks, settings, cancellationToken);
                await using var output = new MemoryStream();
                _ = await creator.SaveAsync(output, cancellationToken);
                using var reopened = PdfDocumentReader.Open(output.ToArray(), null);
                await Assert.That(reopened.PageCount).IsEqualTo(count);
                var all = string.Join('\n', Enumerable.Range(0, count).Select(index => PdfDocumentText.GetTextPage(reopened, index).Text));
                await Assert.That(all).Contains(title);
                await Assert.That(all).Contains("Sample");
                await Assert.That(all).Contains("Last cell");
                await Assert.That(all).Contains(last);
            },
            iter: Samples);
}
