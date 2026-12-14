// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the optimiser's report sums, and the passes that have nothing to do.</summary>
public sealed class PdfOptimizeReportFuzzTests
{
    /// <summary>The largest size sampled.</summary>
    private const int MaximumSize = 1_000_000;

    /// <summary>The side of a bilevel image, in pixels.</summary>
    private const int Side = 16;

    /// <summary>How close two ratios must be.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The object number of the catalog.</summary>
    private const int Catalog = 1;

    /// <summary>The object number of the page tree.</summary>
    private const int Tree = 2;

    /// <summary>The object number of the page.</summary>
    private const int Leaf = 3;

    /// <summary>The object number of the structure tree.</summary>
    private const int Structure = 4;

    /// <summary>The size of the cross-reference table.</summary>
    private const int Size = 5;

    /// <summary>The report and each saving give their differences, and a category without savings gives an empty one.</summary>
    [Test]
    public void SumsMatchTheirSizes() =>
        Gen.Select(Gen.Long[0, MaximumSize], Gen.Long[0, MaximumSize], Gen.Enum<PdfOptimizeCategory>(), Gen.Enum<PdfOptimizeCategory>()).Sample(
            static (before, after, held, asked) =>
            {
                var saving = new PdfOptimizeSaving(held, 1, before, after);
                var report = new PdfOptimizeReport(before, after, default, [saving], [], [], []);
                return saving.BytesSaved == before - after
                    && report.BytesSaved == before - after
                    && Math.Abs(report.SizeRatio - (before > 0 ? (double)after / before : 1)) < Tolerance
                    && report.GetSaving(asked) == (asked == held ? saving : new(asked, 0, 0, 0));
            });

    /// <summary>A report of an empty source, or of a file kept at its size, has a ratio of one.</summary>
    [Test]
    public void EmptyAndUnchangedSourcesHaveAUnitRatio() =>
        Gen.Long[1, MaximumSize].Sample(static size =>
            Math.Abs(new PdfOptimizeReport(0, size, default, [], [], [], []).SizeRatio - 1) < Tolerance
            && Math.Abs(new PdfOptimizeReport(size, size, default, [], [], [], []).SizeRatio - 1) < Tolerance);

    /// <summary>A limit that nothing can beat gives no JBIG2 coding.</summary>
    [Test]
    public void NoCodingBeatsAnEmptyLimit() =>
        Gen.Select(Gen.Long[-MaximumSize, 0], Gen.Enum<PdfJbig2Mode>()).Sample(static (limit, mode) =>
            BilevelJbig2.Choose(new byte[Side * Side], Side, Side, mode, limit, CancellationToken.None) is null);

    /// <summary>A document with a structure tree keeps it, and no tags are inferred.</summary>
    [Test]
    public void TaggedDocumentsGetNoInferredTags() =>
        Gen.Bool.Sample(
            static quality =>
            {
                var file = new RawPdf()
                    .Object(Catalog, "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>")
                    .Object(Tree, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
                    .Object(Leaf, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>")
                    .Object(Structure, "<< /Type /StructTreeRoot >>")
                    .Table(Size, "/Root 1 0 R")
                    .ToArray();
                using var document = PdfDocumentReader.Open(file, null);
                using var output = new MemoryStream();
                var options = (quality ? PdfOptimizeOptions.KeepQuality : PdfOptimizeOptions.Balanced) with { AddInferredTags = true };
                var report = PdfOptimizer.Optimize(document, output, options);
                return !report.TagsInferred && report.Skipped.Count > 0;
            },
            iter: 2);
}
