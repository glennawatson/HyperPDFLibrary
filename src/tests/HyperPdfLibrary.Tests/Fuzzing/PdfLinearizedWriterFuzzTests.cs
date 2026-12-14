// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page identities, file length and independently decoded hints for generated linearized documents.</summary>
public sealed class PdfLinearizedWriterFuzzTests
{
    /// <summary>The largest generated page tree.</summary>
    private const int MaxPages = 12;

    /// <summary>The number of generated trees to linearize.</summary>
    private const int Samples = 16;

    /// <summary>Both save paths produce files whose hint ranges refer to the correct reopened page objects.</summary>
    /// <param name="cancellationToken">Cancels writing and reading.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PageHintsMatchWrittenObjects(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaxPages], Gen.Bool).SampleAsync(
            async (pages, reportRequested) =>
            {
                using var source = PdfDocumentReader.Open(TestPdf.Create(pages), null);
                await using var output = new MemoryStream();
                var report = new PdfSaveReport();
                if (reportRequested)
                {
                    await PdfLinearizedWriter.SaveAsync(source, output, report, cancellationToken);
                }
                else
                {
                    await PdfLinearizedWriter.SaveAsync(source, output, cancellationToken);
                }

                await Assert.That(report.Failure).IsNull();
                foreach (var file in new[] { output.ToArray(), PdfLinearizedWriter.Save(source) })
                {
                    using var reopened = PdfDocumentReader.Open(file, null);
                    var info = PdfDocumentLinearization.GetInfo(reopened);
                    await Assert.That(info?.FileLength).IsEqualTo(file.LongLength);
                    await Assert.That(info?.PageCount).IsEqualTo(pages);
                    var ranges = await PdfLinearizationHints.GetPageRangesAsync(reopened, cancellationToken);
                    await Assert.That(ranges?.Length).IsEqualTo(pages);
                    for (var index = 0; index < pages; index++)
                    {
                        var location = ranges![index];
                        await Assert.That(location.FirstObjectNumber).IsEqualTo(PdfDocumentPages.GetPage(reopened, index).Id.Number);
                        await Assert.That(location.Offset).IsGreaterThan(0);
                        await Assert.That(PdfDocumentText.GetTextPage(reopened, index).Text).IsEqualTo(PdfDocumentText.GetTextPage(source, index).Text);
                    }
                }
            },
            iter: Samples);
}
