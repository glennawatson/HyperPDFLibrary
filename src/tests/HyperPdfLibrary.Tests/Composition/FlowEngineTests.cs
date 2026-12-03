// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks the limits of flowing items: an item that never finishes, and a cursor that cannot start pages.</summary>
public sealed class FlowEngineTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 200F;

    /// <summary>An item that asks for page after page without end is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ItemsThatNeverFinishAreRefused()
    {
        var cursor = CreateCursor(true);

        await Assert.That(() => FlowEngine.Run([new Endless()], cursor, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>A cursor that cannot start pages refuses to move to a new column or page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CursorsWithoutPagesCannotMoveOn()
    {
        var cursor = CreateCursor(false);

        await Assert.That(cursor.NewPage).Throws<InvalidOperationException>();
        await Assert.That(cursor.BreakPage).Throws<InvalidOperationException>();
    }

    /// <summary>Only the first footnotes of a column pay for the separator line above them.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OnlyTheFirstNotesOfAColumnPayForTheSeparator()
    {
        var cursor = CreateCursor(true);
        List<LaidOutNote> notes = [new("1", [])];

        var first = cursor.GetNotesCost(notes);
        cursor.AddNotes(notes);
        var second = cursor.GetNotesCost(notes);
        var before = cursor.NotesHeight;
        cursor.AddNotesSplit(notes, PageHeight);

        await Assert.That(first).IsGreaterThan(0F);
        await Assert.That(second).IsEqualTo(0F);
        await Assert.That(cursor.NotesHeight).IsEqualTo(before);
    }

    /// <summary>Makes a cursor at the top of the first page of a laid out one-page document.</summary>
    /// <param name="paging">Whether the cursor can start pages.</param>
    /// <returns>The cursor.</returns>
    private static FlowCursor CreateCursor(bool paging)
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("page"));
        var env = new LayoutEnv(composition, DateTimeOffset.UnixEpoch, false);
        var layout = new DocumentLayout(env, CancellationToken.None);
        layout.Run();
        var geometry = PageGeometry.For(composition.Sections[0].Setup, 1, 0F, 0F);
        var cursor = new FlowCursor(env, layout.Pages[0], geometry, paging ? layout : null);
        cursor.Reset(geometry);
        return cursor;
    }

    /// <summary>An item that is never finished.</summary>
    private sealed class Endless : Flowable
    {
        /// <inheritdoc/>
        internal override float MeasureStart(FlowCursor cursor) => 0F;

        /// <inheritdoc/>
        internal override PlaceResult Place(FlowCursor cursor) => PlaceResult.NeedsPage;
    }
}
