// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Editing;
using HyperPdfLibrary.Tests.Robustness;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks hints against independent cross-reference offsets and the lengths of actual page groups.</summary>
public sealed class PdfLinearizationHintsFuzzTests
{
    /// <summary>The size of the generated primary hint stream.</summary>
    private const int HintLength = 78;

    /// <summary>Each writer layout must point to the actual page dictionary and declare the correct file length.</summary>
    /// <returns>The generated layout checks.</returns>
    [Test]
    public Task PageGroupsCoverTheirOwnObjects() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).SampleAsync(static async (write, streams, padding) =>
        {
            using var budget = FuzzInputs.Budget();
            using var book = PdfDocumentReader.Open(CarryTestDocuments.CreateBook(), null);
            var bytes = write ? PdfLinearizedWriter.Save(book) : LinearizedDocuments.Create(streams, padding);
            using var doc = PdfDocumentReader.Open(bytes, null);
            var info = await PdfDocumentLinearization.GetInfoAsync(doc, budget.Token);
            var pages = await PdfLinearizationHints.GetPageRangesAsync(doc, budget.Token);
            await Assert.That(info!.FileLength).IsEqualTo(bytes.Length);
            await Assert.That(info.PageCount).IsEqualTo(doc.PageCount);
            await Assert.That(pages!.Length).IsEqualTo(doc.PageCount);
            await Assert.That(pages[info.FirstPageIndex].FirstObjectNumber).IsEqualTo(info.FirstPageObjectNumber);
            await Assert.That(info.MainXrefOffset).IsLessThan(info.FileLength);
            foreach (var range in pages)
            {
                await Assert.That(range.Offset).IsEqualTo(StoreRevisions.GetDefinitionOffset(doc.Objects, range.FirstObjectNumber));
                await Assert.That(range.ObjectCount).IsGreaterThan(0);
                await Assert.That(range.Offset + range.Length).IsLessThanOrEqualTo(info.FileLength);
            }

            var faults = await PdfDocumentCheck.CheckAsync(doc, new() { DecodeStreams = streams, ParseContent = write }, budget.Token);
            await Assert.That(faults.Faults.Any(static fault => fault.Code == PdfDiagnosticCode.BadLinearization)).IsFalse();
        });

    /// <summary>Changing hint bytes cannot change the page tree. If the decoded hints are rejected, the checker must explain why.</summary>
    /// <returns>The generated hint and checker comparisons.</returns>
    [Test]
    public Task ChangedHintsDoNotChangeThePageTree() =>
        Gen.Select(Gen.Bool, Gen.Int[0, HintLength - 1], Gen.Byte).SampleAsync(static async (overflow, index, value) =>
        {
            using var budget = FuzzInputs.Budget();
            var bytes = overflow ? LinearizedDocuments.CreateWithSecondHint() : LinearizedDocuments.Create(false);
            using var original = PdfDocumentReader.Open(bytes, null);
            var info = (await PdfDocumentLinearization.GetInfoAsync(original, budget.Token))!;
            var offset = (int)info.Hints[0].Offset;
            var marker = "stream\n"u8;
            var start = offset + bytes.AsSpan(offset).IndexOf(marker) + marker.Length;
            bytes[start + index] = value;
            using var doc = PdfDocumentReader.Open(bytes, null);
            var pages = await PdfLinearizationHints.GetPageRangesAsync(doc, budget.Token);
            var sync = ReadRanges(doc, budget.Token);
            var report = await PdfDocumentCheck.CheckAsync(doc, PdfCheckOptions.Default, budget.Token);
            await Assert.That(doc.PageCount).IsEqualTo(LinearizedDocuments.PageCount);
            if (pages is null)
            {
                await Assert.That(sync).IsNull();
                await Assert.That(report.Faults.Any(static item => item.Code == PdfDiagnosticCode.BadLinearization)).IsTrue();
            }
            else
            {
                await Assert.That(pages.AsSpan().SequenceEqual(sync)).IsTrue();
                await Assert.That(Array.TrueForAll(pages, range => range.Offset > 0 && range.Length > 0 && range.Length <= bytes.Length - range.Offset)).IsTrue();
            }
        });

    /// <summary>Zero-width packed IDs all mean zero regardless of their count. A missing shared table has no slot zero.</summary>
    [Test]
    public void ImplicitIdentifiersNeedNoData() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (hasObjects, empty, extra) =>
        {
            var bits = new PdfHintBits([], 0);
            var count = empty ? 0 : uint.MaxValue + (long)extra;
            var valid = PdfLinearizationHints.ReadIdentifiers(ref bits, count, 0, hasObjects ? 1 : 0, CancellationToken.None);
            return valid == (empty || hasObjects) && bits.PositionBits == 0;
        });

    /// <summary>Reads the same on-disk hints using the synchronous entry point.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The synchronously decoded ranges.</returns>
    private static PdfHintPageRange[]? ReadRanges(PdfDocument document, CancellationToken cancellationToken) =>
        PdfLinearizationHints.GetPageRanges(document, cancellationToken);
}
