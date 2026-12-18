// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Document;

/// <summary>A document tells its subscribers when an edit, an undo or a redo changed its objects.</summary>
public sealed class PdfDocumentChangedTests
{
    /// <summary>The changes an undo then a redo make.</summary>
    private const int UndoAndRedo = 2;

    /// <summary>A committed edit raises the event once, with the history record and not undone.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EditRaisesChangedWithItsRecord()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var seen = new List<Seen>();
        document.Changed += (_, change) => seen.Add(new(change.Record is not null, change.Undone));

        _ = AddBookmark(document);

        await Assert.That(seen.Count).IsEqualTo(1);
        await Assert.That(seen[0].HasRecord).IsTrue();
        await Assert.That(seen[0].Undone).IsFalse();
    }

    /// <summary>An undo raises the event as undone, and the redo after it raises it as not undone.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UndoAndRedoRaiseChangedWithTheDirection()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        _ = AddBookmark(document);
        var seen = new List<Seen>();
        document.Changed += (_, change) => seen.Add(new(change.Record is not null, change.Undone));

        var undone = PdfDocumentEditing.Undo(document);
        var redone = PdfDocumentEditing.Redo(document);

        await Assert.That(undone && redone).IsTrue();
        await Assert.That(seen.Count).IsEqualTo(UndoAndRedo);
        await Assert.That(seen[0].Undone).IsTrue();
        await Assert.That(seen[1].Undone).IsFalse();
    }

    /// <summary>The event reports the document that changed, with its outline already updated.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChangedReportsTheDocumentWithItsOutlineAlreadyUpdated()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        object? reported = null;
        var before = PdfDocumentNavigation.GetOutline(document).Count;
        var bookmarks = 0;
        document.Changed += (sender, _) =>
        {
            reported = sender;
            bookmarks = PdfDocumentNavigation.GetOutline((PdfDocument)sender!).Count;
        };

        _ = AddBookmark(document);

        await Assert.That(ReferenceEquals(reported, document)).IsTrue();
        await Assert.That(bookmarks).IsEqualTo(before + 1);
    }

    /// <summary>A subscriber that has been removed is not told about later changes.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RemovedSubscriberHearsNothing()
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var count = 0;
        EventHandler<PdfDocumentChangedEventArgs> handler = (_, _) => count++;
        document.Changed += handler;
        document.Changed -= handler;

        _ = AddBookmark(document);

        await Assert.That(count).IsEqualTo(0);
    }

    /// <summary>Adds a bookmark that goes to the first page.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The new bookmark.</returns>
    private static PdfObjectId AddBookmark(PdfDocument document) =>
        PdfDocumentOutlineEditing.AddBookmark(document, default, new("Start", PdfBookmarkTarget.ToPage(PdfExplicitDestination.FitPage(0))));

    /// <summary>What one change reported.</summary>
    /// <param name="HasRecord">Whether it made a history record.</param>
    /// <param name="Undone">Whether the record was undone.</param>
    private readonly record struct Seen(bool HasRecord, bool Undone);
}
