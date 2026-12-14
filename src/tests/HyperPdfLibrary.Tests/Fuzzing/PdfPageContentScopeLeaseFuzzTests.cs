// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page content leases with and without a scope, after a scope closes, and when content cannot be read.</summary>
public sealed class PdfPageContentScopeLeaseFuzzTests
{
    /// <summary>A page content stream longer than the decode limit the document is opened with.</summary>
    private const string Oversized = "<< /Length 20 >>\nstream\n0 0 1 1 re f 0 0 1 m\nendstream";

    /// <summary>The largest decode limit that is still too small for the content.</summary>
    private const int TooSmall = 19;

    /// <summary>A page's content is leased the same with and without a scope, and a scope closed twice serves nothing.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void AClosedScopeServesNothing(CancellationToken cancellationToken) =>
        Gen.Bool.Sample(twice =>
        {
            using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
            var page = PdfDocumentPages.GetPage(document, 0);
            using var alone = PdfPageContentScope.Lease(document, page, cancellationToken);
            if (PdfPageContentScope.TryLease(document, page, cancellationToken, out _))
            {
                return false;
            }

            var scope = PdfPageContentScope.Begin(document);
            using var first = PdfPageContentScope.Lease(document, page, cancellationToken);
            var served = PdfPageContentScope.TryLease(document, page, cancellationToken, out var shared);
            var same = served && shared.Content.SequenceEqual(alone.Content) && first.Content.SequenceEqual(alone.Content);
            scope.Dispose();
            if (twice)
            {
                scope.Dispose();
            }

            // A reader that already holds the closed scope gets nothing from it.
            document.State.PageContentScope = scope;
            using var after = PdfPageContentScope.Lease(document, page, cancellationToken);
            document.State.PageContentScope = null;
            return same && after.Content.SequenceEqual(alone.Content);
        });

    /// <summary>Content over the decode limit is not leased, and leasing it throws.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void UnreadableContentIsNotKept(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Int[1, TooSmall]).Sample((array, limit) =>
        {
            var bytes = MiniPdf.Build(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Contents {(array ? "[4 0 R]" : "4 0 R")} >>",
                Oversized);
            using var document = PdfDocumentReader.OpenWith(bytes, new PdfOpenOptions { MaxDecompressedBytes = limit });
            var page = PdfDocumentPages.GetPage(document, 0);
            using var scope = PdfPageContentScope.Begin(document);
            var leased = PdfPageContentScope.TryLease(document, page, cancellationToken, out var lease);
            lease.Dispose();
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            var refused = false;
            try
            {
                using var other = PdfPageContentScope.Lease(document, page, cancelled.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or PdfException)
            {
                // An array of streams observes the token between parts; a single unfiltered stream meets the limit first.
                refused = ex is OperationCanceledException == array;
            }

            return !leased && refused;
        });
}
