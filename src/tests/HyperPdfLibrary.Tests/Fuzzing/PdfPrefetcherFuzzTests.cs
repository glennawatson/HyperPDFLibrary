// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks deferred byte-range loads against the references in the page, outline and measurement trees.</summary>
public sealed class PdfPrefetcherFuzzTests
{
    /// <summary>The object containing the annotation pointed to by an indirect array.</summary>
    private const int LinkNumber = 5;

    /// <summary>The number of generated graphs.</summary>
    private const int Samples = 24;

    /// <summary>A cold walk reaches objects behind indirect arrays. A second walk at the same cache generation does not load them again.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task IndirectArraysParticipateInReadAhead() =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            static async (extra, separate) =>
            {
                var bytes = StructureDocuments.Build(
                    "/Outlines << /First 6 0 R >>",
                    "/Annots 4 0 R /VP [7 0 R] /Thumb 1 0 R /PieceInfo 2 0 R /ColorSpace 7 0 R",
                    "[5 0 R]",
                    "<< /Subtype /Link /Rect [0 0 1 1] /Dest [3 0 R /Fit] >>",
                    "<< /Title (chapter) /Dest [3 0 R /Fit] >>",
                    "<< /BBox [0 0 1 1] /Name (map) >>");
                using var source = new DeferredSource(bytes);
                using var doc = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
                using var budget = FuzzInputs.Budget();
                var token = budget.Token;
                var page = PdfDocumentPages.GetPage(doc, 0);
                var start = new PdfDictionary(doc.Objects);
                start.Set(KnownName.Annots, page.Dictionary.GetRaw(KnownName.Annots));
                source.Pause();
                var load = PdfPrefetcher.PrefetchAsync(doc.Objects, start, PdfPrefetchKind.Page, token);
                await Assert.That(load.IsCompleted).IsFalse();
                source.Resume();
                await load;
                await Assert.That(StoreExtents.TryGetExtent(doc.Objects, LinkNumber, out var offset, out _)).IsTrue();
                await Assert.That(source.Loaded.Exists(range => offset >= range.Offset && offset < range.Offset + range.Length)).IsTrue();
                var before = source.Loaded.Count;
                await PdfPrefetcher.PrefetchAsync(doc.Objects, start, PdfPrefetchKind.Page, token);
                await Assert.That(source.Loaded.Count).IsEqualTo(before);
                source.Pause();
                var links = PdfDocumentLinks.GetLinksAsync(doc, 0, token);
                source.Resume();
                await Assert.That((await links).Count).IsEqualTo(1);
                source.Pause();
                var outline = PdfDocumentNavigation.GetOutlineAsync(doc, token);
                source.Resume();
                await Assert.That((await outline).Count).IsEqualTo(1);
                source.Pause();
                var views = PdfDocumentMeasure.GetViewportsAsync(doc, 0, token);
                source.Resume();
                await Assert.That((await views).Single().Name).IsEqualTo("map");
                source.Pause();
                var pageLoad = PdfDocumentPages.GetPageAsync(doc, 0, token);
                source.Resume();
                await Assert.That(await pageLoad).IsSameReferenceAs(page);
                await PdfDocumentPages.PrefetchPageAsync(doc, page, token);
                await PdfDocumentPages.PrefetchPageAsync(doc, 0, token);
                var walk = separate ? PdfPrefetchKind.Separation : PdfPrefetchKind.PageTree;
                await PdfPrefetcher.PrefetchAsync(doc.Objects, separate ? page.Dictionary : doc.Catalog.GetDictionary(KnownName.Pages)!, walk, token);
                source.Loaded.Clear();
                source.Budget = extra + 1;
                await PdfPrefetcher.PrefetchFileAsync(source, token);
                await Assert.That(source.Loaded[0].Offset).IsEqualTo(0L);
                await Assert.That(source.Loaded[^1].Offset + source.Loaded[^1].Length).IsEqualTo(source.Length);
            },
            iter: Samples);

    /// <summary>Holds PDF bytes in memory and allows a test to release outstanding reads without relying on a timer.</summary>
    /// <param name="bytes">The file.</param>
    internal sealed class DeferredSource(byte[] bytes) : PdfByteSource
    {
        /// <summary>The signal for a paused read, or null when reads complete immediately.</summary>
        private TaskCompletionSource? _pending;

        /// <summary>The generation of the simulated cache.</summary>
        private long _generation;

        /// <inheritdoc/>
        public override long Length => bytes.Length;

        /// <summary>Gets the ranges requested from the current file.</summary>
        internal List<PdfByteRange> Loaded { get; } = [];

        /// <summary>Gets or sets how many bytes a walk can prefetch.</summary>
        internal long Budget { get; set; } = bytes.Length;

        /// <summary>Gets or sets what runs before each request, such as a fault a test injects.</summary>
        internal Action? Accessed { get; set; }

        /// <inheritdoc/>
        internal override long PrefetchBudget => Budget;

        /// <inheritdoc/>
        internal override bool NeedsPrefetch => true;

        /// <inheritdoc/>
        internal override long CacheGeneration => _generation;

        /// <inheritdoc/>
        public override ValueTask PrefetchAsync(long offset, long length, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Accessed?.Invoke();
            Loaded.Add(new(offset, length));
            return Volatile.Read(ref _pending) is { } pending ? new(pending.Task.WaitAsync(cancellationToken)) : ValueTask.CompletedTask;
        }

        /// <summary>Evicts the previous cached generation and starts deferring reads.</summary>
        internal void Pause()
        {
            _generation++;
            Volatile.Write(ref _pending, new(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        /// <summary>Completes any outstanding read.</summary>
        internal void Resume() => Interlocked.Exchange(ref _pending, null)?.SetResult();

        /// <inheritdoc/>
        private protected override int ReadCore(long offset, Span<byte> destination)
        {
            Accessed?.Invoke();
            bytes.AsSpan((int)offset, destination.Length).CopyTo(destination);
            return destination.Length;
        }

        /// <inheritdoc/>
        private protected override PdfByteLease LeaseCore(long offset, int length)
        {
            Accessed?.Invoke();
            return new(bytes.AsSpan((int)offset, length));
        }
    }
}
