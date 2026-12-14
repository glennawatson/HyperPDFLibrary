// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Tests.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks optimized output and report accounting against documents with independently chosen features.</summary>
public sealed class PdfOptimizerFuzzTests
{
    /// <summary>The side of the smallest test image in pixels.</summary>
    private const int MinimumSide = 16;

    /// <summary>The largest test side in pixels.</summary>
    private const int MaximumSide = 64;

    /// <summary>How many sets of options are applied to the complete set of sample documents.</summary>
    private const int Samples = 6;

    /// <summary>Rewriting fonts, images, content and structure preserves the pages and reports exactly the bytes written.</summary>
    /// <param name="cancellationToken">Cancels optimization.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task RewrittenFilesAgreeWithReports(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[MinimumSide, MaximumSide], Gen.Bool, Gen.Bool).SampleAsync(
            async (side, snapshot, smaller) =>
            {
                var options = (smaller ? PdfOptimizeOptions.Smaller : PdfOptimizeOptions.KeepQuality) with
                {
                    Cleanup = PdfCleanupItems.All,
                    AddInferredTags = !smaller,
                    GuessLanguage = smaller,
                    UseObjectStreams = snapshot,
                };
                byte[][] files =
                [
                    OptimizerSamples.Photo(side, MinimumSide, string.Empty), OptimizerSamples.Masked(side, MinimumSide), OptimizerSamples.ColorKeyed(side, MinimumSide),
                    OptimizerSamples.EmbeddedFont(snapshot), OptimizerSamples.EmbeddedCffFont(smaller),
                    OptimizerSamples.Clutter(), OptimizerSamples.Duplicates(), OptimizerSamples.UntaggedText(smaller ? "Sample" : null),
                ];

                // Both entry points run in every sample: the first file takes the drawn one, and they alternate from there.
                var useSnapshot = !snapshot;
                foreach (var file in files)
                {
                    useSnapshot = !useSnapshot;
                    using var source = ManagedTestRegistration.Open(file, null);
                    var pages = source.PageCount;
                    await using var destination = new MemoryStream();
                    var report = useSnapshot
                        ? await PdfOptimizer.OptimizeSnapshotAsync(source, destination, options, null, cancellationToken)
                        : await PdfOptimizer.OptimizeAsync(source, destination, options, null, cancellationToken);
                    await Assert.That(report.BytesAfter).IsEqualTo(destination.Length);
                    await Assert.That(report.BytesSaved).IsEqualTo(file.Length - destination.Length);
                    await Assert.That(report.SizeRatio).IsEqualTo((double)destination.Length / file.Length);
                    using var read = PdfDocumentReader.Open(destination.ToArray(), null);
                    await Assert.That(read.PageCount).IsEqualTo(pages);
                    foreach (var saving in report.Savings)
                    {
                        await Assert.That(report.GetSaving(saving.Category)).IsEqualTo(saving);
                    }
                }
            },
            iter: Samples);

    /// <summary>The synchronous overloads both produce readable files with the original page text.</summary>
    [Test]
    public void SynchronousOverloadsPreserveText() =>
        Gen.Bool.Sample(
            static compact =>
            {
                var options = PdfOptimizeOptions.Balanced with { UseObjectStreams = compact };
                var bytes = OptimizerSamples.UntaggedText("Page text");
                using var source = ManagedTestRegistration.Open(bytes, null);
                using var first = new MemoryStream();
                using var second = new MemoryStream();
                var firstReport = PdfOptimizer.Optimize(source, first, options);
                var secondReport = PdfOptimizer.Optimize(source, second, options, null, CancellationToken.None);
                using var copy = PdfDocumentReader.Open(second.ToArray(), null);
                return first.Length == firstReport.BytesAfter && second.Length == secondReport.BytesAfter
                    && PdfDocumentText.GetTextPage(copy, 0).Text == PdfDocumentText.GetTextPage(source, 0).Text;
            },
            iter: Samples);
}
