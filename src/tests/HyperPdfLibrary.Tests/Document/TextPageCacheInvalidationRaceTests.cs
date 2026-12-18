// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Document;

/// <summary>Reading a page's text while an edit clears the text cache never fails, because the reader keeps the cache it made.</summary>
public sealed class TextPageCacheInvalidationRaceTests
{
    /// <summary>The two threads that race: one reads text, one clears the cache.</summary>
    private const int Racers = 2;

    /// <summary>The text pages of a document are readable while the text cache is cleared again and again.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task TextReadsSucceedWhileTheCacheIsCleared(CancellationToken cancellationToken)
    {
        using var document = ManagedTestRegistration.Open(TestPdf.CreateTextFilled(1, 1), null);
        using var start = new Barrier(Racers);
        var race = new RaceJob(document, start, cancellationToken);
        var clearer = DedicatedThread.Run(race, static job => job.ClearRepeatedly(), cancellationToken);
        var reader = DedicatedThread.Run(race, static job => job.ReadRepeatedly(), cancellationToken);

        var failures = await reader;
        await clearer;

        await Assert.That(failures).IsEqualTo(0);
    }

    /// <summary>The two sides of a race on an open document.</summary>
    /// <param name="Document">The document.</param>
    /// <param name="Start">The barrier both sides meet at.</param>
    /// <param name="CancellationToken">Cancels the waiting.</param>
    private sealed record RaceJob(PdfDocument Document, Barrier Start, CancellationToken CancellationToken)
    {
        /// <summary>The reads and clears each side makes.</summary>
        private const int Rounds = 3_000_000;

        /// <summary>Clears the text cache over and over once both sides are ready.</summary>
        internal void ClearRepeatedly()
        {
            Start.SignalAndWait(CancellationToken);
            for (var round = 0; round < Rounds; round++)
            {
                PdfDocumentPageContent.InvalidatePageContent(Document);
            }
        }

        /// <summary>Reads the first page's text over and over once both sides are ready.</summary>
        /// <returns>The number of reads that failed.</returns>
        internal int ReadRepeatedly()
        {
            Start.SignalAndWait(CancellationToken);
            var failures = 0;
            for (var round = 0; round < Rounds; round++)
            {
                try
                {
                    _ = PdfDocumentText.GetTextPages(Document);
                }
                catch (PdfException)
                {
                    failures++;
                }
            }

            return failures;
        }
    }
}
