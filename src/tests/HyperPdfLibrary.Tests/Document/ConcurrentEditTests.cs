// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Document;

/// <summary>Edits made from several threads at once wait for each other instead of failing.</summary>
public sealed class ConcurrentEditTests
{
    /// <summary>The edits started at the same moment.</summary>
    private const int Edits = 32;

    /// <summary>The pages of the document.</summary>
    private const int Pages = 3;

    /// <summary>Many bookmarks added from many threads at once all land, each as its own undo step.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task ParallelBookmarkAddsAllSucceed(CancellationToken cancellationToken)
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(Pages), null);
        var before = PdfDocumentNavigation.GetOutline(document).Count;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new Task[Edits];
        for (var i = 0; i < tasks.Length; i++)
        {
            var title = $"Bookmark {i}";
            tasks[i] = Task.Run(
                async () =>
                {
                    await start.Task;
                    _ = await PdfDocumentOutlineEditing.AddBookmarkAsync(document, default, -1, new(title, PdfBookmarkTarget.ToPage(PdfExplicitDestination.FitPage(0))), cancellationToken);
                },
                cancellationToken);
        }

        start.SetResult();
        await Task.WhenAll(tasks);

        await Assert.That(PdfDocumentNavigation.GetOutline(document).Count).IsEqualTo(before + Edits);
    }
}
