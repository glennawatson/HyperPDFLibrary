// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that reconstructing a tagged report keeps its editable text, links and rows.</summary>
public sealed class PdfCompositionReaderFuzzTests
{
    /// <summary>The smallest page height, leaving space for all four blocks.</summary>
    private const int MinimumHeight = 500;

    /// <summary>The number of tagged reports to compose and read back.</summary>
    private const int Reports = 12;

    /// <summary>Each generated heading, link, list item and cell survives reconstruction in document order.</summary>
    /// <param name="cancellationToken">Cancels composition and reconstruction.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task ReconstructsTextAndTargets(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Char['A', 'Z'], Gen.Byte, Gen.Bool).SampleAsync(
            async (letter, extra, customSetup) =>
            {
                var creator = CompositionKit.CreateCreator(true);
                var target = PdfLinkTarget.ToUri($"https://example.org/{letter}");
                var heading = $"Report {letter}";
                var linked = $"Entry {letter}";
                var header = $"Column {letter}";
                var value = $"Value {extra}";
                var grid = new PdfGrid([PdfGridColumn.Star(1)], [PdfGridRow.Of(header), PdfGridRow.Of(value)]) { HeaderRows = 1 };
                var source = CompositionKit.Compose(
                    creator,
                    MinimumHeight + extra,
                    PdfParagraph.Of(heading) with { Style = PdfStyleNames.GetHeading(1) },
                    PdfParagraph.Of(new PdfRun("See "), PdfHyperlink.To(target, linked)),
                    PdfList.Bulleted(linked),
                    grid);
                _ = await PdfComposer.ComposeAsync(creator, source, null, cancellationToken);
                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                var options = customSetup ? new PdfReconstructionOptions { Setup = CompositionKit.CreateSetup(MinimumHeight - 1) } : null;
                var result = PdfCompositionReader.Read(document, source.Styles, options, cancellationToken);
                var section = result.Composition.Sections.Single();
                var paragraphs = section.Blocks.OfType<PdfParagraph>().ToArray();
                var link = paragraphs[1].Inlines.OfType<PdfHyperlink>().Single();
                var table = section.Blocks.OfType<PdfGrid>().Single();
                await Assert.That(section.Setup.Size.Height).IsEqualTo(customSetup ? MinimumHeight - 1 : MinimumHeight + extra);
                await Assert.That(paragraphs[0].Style).IsEqualTo(PdfStyleNames.GetHeading(1));
                await Assert.That(paragraphs[0].Inlines.OfType<PdfRun>().Single().Text).IsEqualTo(heading);
                await Assert.That(link.Target).IsEqualTo(target);
                await Assert.That(link.Content.OfType<PdfRun>().Single().Text).IsEqualTo(linked);
                await Assert.That(section.Blocks.OfType<PdfList>().Single().Items.Count).IsEqualTo(1);
                await Assert.That(table.HeaderRows).IsEqualTo(1);
                await Assert.That(table.Rows.SelectMany(static r => r.Cells).SelectMany(static c => c.Blocks).OfType<PdfParagraph>()
                    .SelectMany(static p => p.Inlines).OfType<PdfRun>().Select(static r => r.Text).SequenceEqual([header, value])).IsTrue();
                await Assert.That(result.Notes).IsEmpty();
            },
            iter: Reports);

    /// <summary>A document without pages gets the requested setup or the default, not a fabricated page size or content.</summary>
    [Test]
    public void EmptyDocumentsHaveAnEmptySection() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (extra, customSetup) =>
        {
            using var document = PdfDocumentReader.Open(MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Count 0 /Kids [] >>"), null);
            var styles = CompositionKit.CreateStyles(CompositionKit.CreateCreator(false));
            var setup = CompositionKit.CreateSetup(MinimumHeight + extra);
            var result = PdfCompositionReader.Read(document, styles, customSetup ? new() { Setup = setup } : null, CancellationToken.None);
            var section = result.Composition.Sections.Single();
            return section.Blocks.Count == 0 && section.Setup == (customSetup ? setup : new PdfPageSetup()) && result.Notes.Count == 0;
        });
}
