// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks optional-content findings for streamed and in-memory files with the same layer settings.</summary>
public sealed class AccessibilityOptionalContentPrefetchFuzzTests
{
    /// <summary>The number of generated combinations of claim, title and configuration layout.</summary>
    private const int Samples = 12;

    /// <summary>Fetching layer configurations from a stream must not change the findings relative to a memory source.</summary>
    /// <returns>The generated comparisons.</returns>
    [Test]
    public Task StreamingMatchesMemory() =>
        Gen.Select(Gen.OneOf(1, PdfUaClaim.Part2), Gen.Bool, Gen.Bool).SampleAsync(
            static async (part, title, indirect) =>
            {
                var bytes = OptionalContentPdf.Create(AccessibilityPdfs.Packet(part, title), indirect);
                using var budget = FuzzInputs.Budget();
                using var memory = await PdfDocumentReader.OpenAsync(bytes, null, budget.Token);
                await using var source = new ThrottledStream(bytes, TimeSpan.Zero);
                using var stream = await PdfDocumentReader.OpenAsync(source, null, budget.Token);
                var expected = await PdfDocumentAccessibility.GetAccessibilityReportAsync(memory, budget.Token);
                var syncReads = source.SyncReads;
                var actual = await PdfDocumentAccessibility.GetAccessibilityReportAsync(stream, budget.Token);
                await Assert.That(actual.Counts.SequenceEqual(expected.Counts)).IsTrue();
                await Assert.That(source.SyncReads).IsEqualTo(syncReads);
            },
            iter: Samples);

    /// <summary>Missing configuration dictionaries and unsupported claims produce the same findings as the memory scan.</summary>
    /// <param name="properties">The malformed or incomplete layer settings.</param>
    /// <returns>The generated comparisons.</returns>
    [Test]
    [Arguments("true")]
    [Arguments("<< >>")]
    [Arguments("<< /D null /Configs [null << /Name (Visible) >>] >>")]
    public Task IncompleteConfigurationsMatchTheMemoryScan(string properties) =>
        Gen.OneOf(0, PdfUaClaim.Part1, PdfUaClaim.Part2).SampleAsync(
            async part =>
            {
                var padding = new string(' ', StreamPdfByteSource.PageSize);
                var bytes = StructureDocuments.Build(
                    "/Metadata 4 0 R /OCProperties 6 0 R",
                    string.Empty,
                    MiniPdf.Stream("/Type /Metadata /Subtype /XML", AccessibilityPdfs.Packet(part, true)),
                    MiniPdf.Stream(string.Empty, padding),
                    properties,
                    MiniPdf.Stream(string.Empty, padding));
                using var budget = FuzzInputs.Budget();
                await using var source = new ThrottledStream(bytes, TimeSpan.Zero);
                using var streamed = await PdfDocumentReader.OpenWithAsync(source, new PdfOpenOptions { CacheBytes = StreamPdfByteSource.PageSize }, budget.Token);
                using var memory = await PdfDocumentReader.OpenAsync(bytes, null, budget.Token);
                var expected = await PdfDocumentAccessibility.GetAccessibilityReportAsync(memory, budget.Token);
                var actual = await PdfDocumentAccessibility.GetAccessibilityReportAsync(streamed, budget.Token);
                await Assert.That(actual.Counts.SequenceEqual(expected.Counts)).IsTrue();
            },
            iter: Samples);
}
