// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Editing;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares searches on cached pages with searches during extraction and across the document.</summary>
public sealed class PdfDocumentTextFuzzTests
{
    /// <summary>The largest number of generated pages.</summary>
    private const int MaxPages = 4;

    /// <summary>Cancellation after prefetch is reported by the returned task. A wrong index remains an argument error.</summary>
    /// <returns>The completed extraction and search checks.</returns>
    [Test]
    public Task ReadyPageHonoursCancellationAndReadingOrder() =>
        Gen.Bool.SampleAsync(static async rtl =>
        {
            using var doc = StructureDocuments.Open($"/ViewerPreferences << /Direction /{(rtl ? "R2L" : "L2R")} >>");
            using var stopped = new CancellationTokenSource();
            await stopped.CancelAsync();
            var page = PdfDocumentText.TextPageReady(doc, 0, stopped.Token);
            await Assert.That(async () => await page).Throws<OperationCanceledException>();
            await Assert.That(async () => await PdfDocumentText.TextPageReady(doc, -1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(PdfDocumentText.ExtractText(doc, 0).Text).IsEmpty();
            using var budget = FuzzInputs.Budget();
            using var enumerationBudget = FuzzInputs.Budget();
            await using var pages = PdfDocumentText.GetTextPagesAsync(doc, budget.Token).GetAsyncEnumerator(enumerationBudget.Token);
            await Assert.That(await pages.MoveNextAsync()).IsTrue();
            await Assert.That(pages.Current.Text).IsEmpty();
        });

    /// <summary>A recoverable content read yields an empty text page; cancellation during that same read is not swallowed.</summary>
    [Test]
    public void UnreadableContentDoesNotHideCancellation() =>
        Gen.Bool.Sample(static cancel =>
        {
            using var source = new ContentReadSource(StructureDocuments.Build(string.Empty, "/Contents 4 0 R", MiniPdf.Stream(string.Empty, "BT ET")));
            using var doc = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
            _ = PdfDocumentPages.GetPage(doc, 0);
            _ = StructureDocuments.Dictionary(doc, MaxPages);
            source.Failure = cancel ? new OperationCanceledException() : new InvalidDataException();
            using var budget = FuzzInputs.Budget();
            if (cancel)
            {
                _ = Assert.Throws<OperationCanceledException>(() => PdfDocumentText.ExtractText(doc, 0, budget.Token));
                return true;
            }

            return PdfDocumentText.ExtractText(doc, 0, budget.Token).Text.Length == 0;
        });

    /// <summary>All search entry points agree on the character offsets even before text is cached.</summary>
    /// <returns>The searches.</returns>
    [Test]
    public Task SearchResultsDoNotDependOnCacheState() =>
        Gen.Select(Gen.Int[1, MaxPages], Gen.OneOf("Page", "pAge", "absent", string.Empty), Gen.Bool).SampleAsync(static async (count, query, sensitive) =>
        {
            using var budget = FuzzInputs.Budget();
            using var document = PdfDocumentReader.Open(EditingTestDocuments.CreateFlat(count), null);
            var options = sensitive ? PdfTextSearchOptions.MatchCase : PdfTextSearchOptions.None;
            var expected = query.Length > 0 && "Page".Equals(query, sensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            var before = new List<PdfTextMatch>();
            await PdfDocumentText.FindInPageAsync(document, 0, query, options, before, budget.Token);
            var direct = Search(document, query, options, budget.Token);
            await Assert.That(before.SequenceEqual(direct)).IsTrue();
            await Assert.That(before.Count).IsEqualTo(expected ? 1 : 0);
            var text = PdfDocumentText.GetTextPage(document, 0);
            var cached = new List<PdfTextMatch>();
            PdfDocumentText.FindInPage(document, 0, query, options, cached, static (list, start, length) => list.Add(new(start, length)), budget.Token);
            await Assert.That(before.SequenceEqual(cached)).IsTrue();
            var filters = new PdfTextExtractionOptions(false, sensitive);
            var filtered = await PdfDocumentText.GetTextPageAsync(document, 0, filters, budget.Token);
            await Assert.That(filtered.Text).IsEqualTo(PdfDocumentText.GetTextPage(document, 0, filters).Text);
            await Assert.That(filtered.Text).IsEqualTo(text.Text);
            var matches = await PdfDocumentText.FindAsync(document, query, options, budget.Token).ToArrayAsync(budget.Token);
            await Assert.That(matches.Length).IsEqualTo(expected ? count : 0);
            foreach (var page in matches)
            {
                await Assert.That(page.Matches.SequenceEqual(before)).IsTrue();
            }

            var pages = await PdfDocumentText.GetTextPagesAsync(document, budget.Token).ToArrayAsync(budget.Token);
            await Assert.That(pages.Length).IsEqualTo(count);
            await Assert.That(await PdfDocumentText.GetArticleTextAsync(document, 0, budget.Token)).IsEqualTo(PdfDocumentText.GetArticleText(document, 0));
            using var stopped = new CancellationTokenSource();
            await stopped.CancelAsync();
            _ = Assert.Throws<OperationCanceledException>(() => PdfDocumentText.FindInPage(document, 0, query, options, before, stopped.Token));
        });

    /// <summary>A cold byte range can suspend extraction, while a warm page returns the same cached text.</summary>
    /// <returns>The paused reads.</returns>
    [Test]
    public Task DeferredPageReadsRespectCancellation() =>
        Gen.Int[1, MaxPages].SampleAsync(static async count =>
        {
            using var budget = FuzzInputs.Budget();
            using var source = new PdfPrefetcherFuzzTests.DeferredSource(EditingTestDocuments.CreateFlat(count));
            using var document = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
            source.Pause();
            var pending = PdfDocumentText.GetTextPageAsync(document, count - 1, budget.Token);
            await Assert.That(pending.IsCompleted).IsFalse();
            source.Resume();
            var page = await pending;
            var warm = await PdfDocumentText.GetTextPageAsync(document, count - 1, budget.Token);
            await Assert.That(warm).IsSameReferenceAs(page);
            using var stopped = new CancellationTokenSource();
            await stopped.CancelAsync();
            await Assert.That(async () => await PdfDocumentText.GetTextPageAsync(document, 0, stopped.Token)).Throws<OperationCanceledException>();
        });

    /// <summary>Runs the synchronous list-based search on the first page.</summary>
    /// <param name="document">The document to search.</param>
    /// <param name="query">The search text.</param>
    /// <param name="options">The matching rules.</param>
    /// <param name="cancellationToken">Cancels extraction.</param>
    /// <returns>The character matches.</returns>
    private static List<PdfTextMatch> Search(PdfDocument document, string query, PdfTextSearchOptions options, CancellationToken cancellationToken)
    {
        var matches = new List<PdfTextMatch>();
        PdfDocumentText.FindInPage(document, 0, query, options, matches, cancellationToken);
        return matches;
    }

    /// <summary>A source that can stop reading after the page and stream dictionaries have been loaded.</summary>
    /// <param name="bytes">The original PDF.</param>
    private sealed class ContentReadSource(byte[] bytes) : PdfByteSource
    {
        /// <inheritdoc/>
        public override long Length => bytes.Length;

        /// <summary>Gets or sets the failure for content reads.</summary>
        internal Exception? Failure { get; set; }

        /// <inheritdoc/>
        private protected override int ReadCore(long offset, Span<byte> destination)
        {
            Read(offset, destination.Length).CopyTo(destination);
            return destination.Length;
        }

        /// <inheritdoc/>
        private protected override PdfByteLease LeaseCore(long offset, int length) => new(Read(offset, length));

        /// <summary>Reads bytes or reports the selected failure.</summary>
        /// <param name="offset">The byte offset.</param>
        /// <param name="length">The number of bytes to return.</param>
        /// <returns>The requested bytes.</returns>
        private ReadOnlySpan<byte> Read(long offset, int length) => Failure is { } failure ? throw failure : bytes.AsSpan((int)offset, length);
    }
}
