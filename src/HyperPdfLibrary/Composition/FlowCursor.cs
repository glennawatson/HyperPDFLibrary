// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Where the next piece of content goes: the page, the column and its text area, how far down it is filled, and the room
/// footnotes have taken. Content fills a column, then the next column, then the next page.
/// </summary>
[DebuggerDisplay("FlowCursor: page {Page.Number}, y {Y}")]
internal sealed class FlowCursor
{
    /// <summary>The height in points of the separator above a column's footnotes, with its gap.</summary>
    internal const float NoteSeparatorHeight = 10F;

    /// <summary>How close to the top of the text area the cursor must be to count as being at the top.</summary>
    private const float TopTolerance = 0.01F;

    /// <summary>The share of a column that footnotes carried from the column before may take, so the body always has room.</summary>
    private const float CarriedNotesShare = 0.75F;

    /// <summary>The pager, or <see langword="null"/> for a cursor that never runs out of room.</summary>
    private readonly IPager? _pager;

    /// <summary>The y of the top of the highest footnotes drawn on the page so far, or zero for none.</summary>
    private float _notesFloor;

    /// <summary>Initializes a new instance of the <see cref="FlowCursor"/> class.</summary>
    /// <param name="env">The document and its styles.</param>
    /// <param name="page">The page the content goes on.</param>
    /// <param name="geometry">The text area of the page.</param>
    /// <param name="pager">Starts new pages, or <see langword="null"/> for a cursor that never runs out of room.</param>
    internal FlowCursor(LayoutEnv env, PagePlan page, PageGeometry geometry, IPager? pager)
    {
        Env = env;
        Page = page;
        _pager = pager;
        Reset(geometry);
    }

    /// <summary>Gets the document and its styles.</summary>
    internal LayoutEnv Env { get; }

    /// <summary>Gets or sets the page the content goes on.</summary>
    internal PagePlan Page { get; set; }

    /// <summary>Gets or sets the kind of artifact that content without a structure node is drawn as.</summary>
    internal PdfArtifactKind Artifact { get; set; } = PdfArtifactKind.Layout;

    /// <summary>Gets or sets the x of the left edge of the column's text area.</summary>
    internal float Left { get; set; }

    /// <summary>Gets or sets the width of the column's text area.</summary>
    internal float Width { get; set; }

    /// <summary>Gets or sets the y of the top of the column.</summary>
    internal float Top { get; set; }

    /// <summary>Gets or sets the y of the bottom of the column, above the footnotes.</summary>
    internal float BottomBase { get; set; }

    /// <summary>Gets or sets the y of the top of the free space.</summary>
    internal float Y { get; set; }

    /// <summary>Gets or sets the height the footnotes of the column take, with their separator.</summary>
    internal float NotesHeight { get; set; }

    /// <summary>Gets or sets the space below the last item, which collapses with the space above the next.</summary>
    internal float PendingSpace { get; set; }

    /// <summary>Gets the x of the left edge of the page's text area.</summary>
    internal float PageLeft { get; private set; }

    /// <summary>Gets the width of the page's text area.</summary>
    internal float PageWidth { get; private set; }

    /// <summary>Gets the y of the top of the page's text area.</summary>
    internal float PageTop { get; private set; }

    /// <summary>Gets the y of the bottom of the page's text area.</summary>
    internal float PageBottom { get; private set; }

    /// <summary>Gets or sets the columns new bands of the page are laid out in, or <see langword="null"/> for one column.</summary>
    internal PdfColumns? Columns { get; set; }

    /// <summary>Gets the band of columns the text is in, or <see langword="null"/> when the text is one column as wide as the page.</summary>
    internal ColumnRegion? Region { get; private set; }

    /// <summary>Gets the footnotes reserved at the foot of the column, in order.</summary>
    internal List<NoteSlice> ColumnNotes { get; } = [];

    /// <summary>Gets the parts of footnotes that did not fit their column and go to the foot of the next.</summary>
    internal List<NoteSlice> CarriedNotes { get; } = [];

    /// <summary>Gets the y of the lowest the content may reach, above the footnotes.</summary>
    internal float Bottom => BottomBase + NotesHeight;

    /// <summary>Gets a value indicating whether the cursor is at the top of the column, where nothing has been placed.</summary>
    /// <remarks>
    /// Every item goes on the page that it finds itself at the top of, which is what ends the layout. A page size or margin
    /// that is not a number must count as the top too, or items would ask for new pages without end.
    /// </remarks>
    internal bool AtTop => !(Y < Top - TopTolerance);

    /// <summary>Gets a value indicating whether the cursor is at the top of the page, where nothing has been placed in any column.</summary>
    internal bool AtPageTop => AtTop && !(Top < PageTop - TopTolerance) && (Region is null || Region.Index == 0);

    /// <summary>Gets a value indicating whether the content is measured as one stack, so nothing runs out of room.</summary>
    /// <remarks>A table cell, frame or header has no pages to move on to.</remarks>
    internal bool IsUnbounded { get; init; }

    /// <summary>Gets the height left in the column.</summary>
    internal float Remaining => IsUnbounded ? float.PositiveInfinity : Y - Bottom;

    /// <summary>Gets a value indicating whether the cursor can start new pages.</summary>
    internal bool CanPage => _pager is not null;

    /// <summary>Moves the cursor to the top of a page's text area, in the first column when the text is in columns.</summary>
    /// <param name="geometry">The text area.</param>
    internal void Reset(PageGeometry geometry)
    {
        PageLeft = geometry.Left;
        PageWidth = geometry.Width;
        PageTop = geometry.Top;
        PageBottom = geometry.Bottom;
        _notesFloor = 0F;
        ColumnNotes.Clear();
        StartRegion(geometry.Top);
    }

    /// <summary>Starts a band of the page's columns at a height, or a band one column wide when there are no columns.</summary>
    /// <param name="top">The y of the top of the band.</param>
    internal void StartRegion(float top)
    {
        Top = top;
        Y = top;
        PendingSpace = 0F;
        Region = Columns is { Count: > 1 } columns && CanPage ? CreateRegion(columns, top) : null;
        if (Region is null)
        {
            Left = PageLeft;
            Width = PageWidth;
            BottomBase = PageBottom;
            NotesHeight = 0F;
            ReserveCarriedNotes();
            return;
        }

        EnterColumn(0);
    }

    /// <summary>
    /// Ends the band of columns the text is in: draws the footnotes of the column, the rules between the columns, and puts the
    /// cursor below the lowest column, the full width of the page.
    /// </summary>
    /// <param name="record">Whether the band is balanced, so its height is recorded for the next pass to share evenly between its columns.</param>
    internal void EndRegion(bool record)
    {
        FinishColumn();

        // Footnotes already drawn at the foot of the page keep their place; text that continues on the page stays above them.
        PageBottom = MathF.Max(PageBottom, _notesFloor);
        if (Region is not { } region)
        {
            BottomBase = PageBottom;
            return;
        }

        var lowest = region.GetLowest();
        DrawRules(region, lowest);
        if (record)
        {
            Env.Shared.UsesForwardValues = true;
            Env.Shared.Current.Regions[region.Id] = region.GetContentHeight();
        }

        Region = null;
        Left = PageLeft;
        Width = PageWidth;
        BottomBase = PageBottom;
        Top = PageTop;
        Y = lowest;
        NotesHeight = 0F;
    }

    /// <summary>Moves to the top of the next column, or starts a new page after the last column.</summary>
    internal void NewPage()
    {
        // Only a cursor with pages is ever asked for one: without pages nothing runs out of room.
        var pager = Required.Value(_pager);
        if (Region is { InLastColumn: false } region)
        {
            FinishColumn();
            EnterColumn(region.Index + 1);
            return;
        }

        pager.StartPage(this);
    }

    /// <summary>Starts a new page, whatever column the text is in.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void BreakPage() => Required.Value(_pager).StartPage(this);

    /// <summary>Draws the footnotes of the column and records how far down it was filled.</summary>
    internal void FinishColumn()
    {
        if (Region is { } region)
        {
            region.Lowest[region.Index] = MathF.Min(region.Lowest[region.Index], Y);
        }

        if (ColumnNotes.Count > 0)
        {
            _notesFloor = MathF.Max(_notesFloor, BottomBase + NotesHeight);
        }

        NotePainter.Draw(this);
        NotesHeight = 0F;
    }

    /// <summary>Leaves the space between the last item and the next one, unless the next one starts the column.</summary>
    /// <param name="before">The space the next item wants above it.</param>
    internal void ApplySpace(float before)
    {
        if (!AtTop)
        {
            Y -= MathF.Max(PendingSpace, before);
        }

        PendingSpace = 0F;
    }

    /// <summary>Works out how much room footnotes would take in this column, beyond what is already reserved.</summary>
    /// <param name="notes">The notes to add.</param>
    /// <returns>The extra height in points.</returns>
    internal float GetNotesCost(List<LaidOutNote> notes)
    {
        if (notes.Count == 0)
        {
            return 0F;
        }

        var cost = ColumnNotes.Count == 0 ? NoteSeparatorHeight : 0F;
        foreach (var note in notes)
        {
            cost += note.Height;
        }

        return cost;
    }

    /// <summary>Reserves room for whole footnotes in this column.</summary>
    /// <param name="notes">The notes to add, whose numbers are in the column.</param>
    internal void AddNotes(List<LaidOutNote> notes)
    {
        NotesHeight += GetNotesCost(notes);
        foreach (var note in notes)
        {
            ColumnNotes.Add(note.Whole());
        }
    }

    /// <summary>Reserves room for footnotes in this column, splitting the first that does not fit and carrying the rest to the next column.</summary>
    /// <param name="notes">The notes to add, whose numbers are in the column.</param>
    /// <param name="room">The height the notes may take, with the separator when the column has no notes yet.</param>
    internal void AddNotesSplit(List<LaidOutNote> notes, float room)
    {
        var separator = ColumnNotes.Count == 0 ? NoteSeparatorHeight : 0F;
        room -= separator;
        NotesHeight += separator;
        var carrying = false;
        foreach (var note in notes)
        {
            if (carrying)
            {
                CarriedNotes.Add(note.Whole());
                continue;
            }

            if (note.Height <= room)
            {
                ColumnNotes.Add(note.Whole());
                NotesHeight += note.Height;
                room -= note.Height;
                continue;
            }

            carrying = true;
            var count = note.CountFit(0, room);
            if (count > 0)
            {
                var part = new NoteSlice(note, 0, count, note.Measure(0, count));
                ColumnNotes.Add(part);
                NotesHeight += part.Height;
                CarriedNotes.Add(part.Rest());
            }
            else
            {
                CarriedNotes.Add(note.Whole());
            }

            Env.Report(PdfComposeIssue.NoteContinued, PdfComposeSeverity.Information, $"Footnote {note.Label} is too long for its page and continues on the next.", null, Page.Number);
        }
    }

    /// <summary>Makes a band of columns, with the height the last pass gave it shared between its columns when it is balanced.</summary>
    /// <param name="columns">The columns.</param>
    /// <param name="top">The y of the top of the band.</param>
    /// <returns>The band, or <see langword="null"/> when the columns do not fit and one column is used.</returns>
    private ColumnRegion? CreateRegion(PdfColumns columns, float top)
    {
        ColumnRegion.Measure(Env, columns, PageWidth, out var offsets, out var widths);
        if (offsets.Length == 1)
        {
            return null;
        }

        var id = Env.Shared.NextRegion();
        float? balance = Env.Shared.Previous is { } previous && previous.Regions.TryGetValue(id, out var height) ? MathF.Ceiling(height / offsets.Length) : null;
        return new(id, columns, offsets, widths, top, balance);
    }

    /// <summary>Moves to the top of a column of the band.</summary>
    /// <param name="index">The column, counted from 0.</param>
    private void EnterColumn(int index)
    {
        var region = Required.Value(Region);
        region.Index = index;
        Left = PageLeft + region.Offsets[index];
        Width = region.Widths[index];
        Top = region.Top;
        Y = region.Top;
        BottomBase = region.GetBottom(PageBottom);
        NotesHeight = 0F;
        PendingSpace = 0F;

        // A floating frame makes text wrap only in the column it was placed in.
        Page.Exclusions.Clear();
        ReserveCarriedNotes();
    }

    /// <summary>Reserves room at the foot of a new column for footnote parts carried from the column before.</summary>
    private void ReserveCarriedNotes()
    {
        if (CarriedNotes.Count == 0)
        {
            return;
        }

        var carried = new List<NoteSlice>(CarriedNotes);
        CarriedNotes.Clear();
        var room = ((Top - BottomBase) * CarriedNotesShare) - NoteSeparatorHeight;
        NotesHeight += NoteSeparatorHeight;
        var placedLine = false;
        for (var i = 0; i < carried.Count; i++)
        {
            var slice = carried[i];

            // An empty note has no line to make room for, even where the column has less than none.
            if (slice.Count == 0 || slice.Height <= room)
            {
                ColumnNotes.Add(slice);
                NotesHeight += slice.Height;
                room -= slice.Height;
                placedLine |= slice.Count > 0;
                continue;
            }

            // At least one line goes in every column, so a note longer than any column still ends.
            var count = Math.Max(placedLine ? 0 : 1, slice.Note.CountFit(slice.First, room));
            if (count > 0)
            {
                var part = slice with { Count = count, Height = slice.Note.Measure(slice.First, count) };
                ColumnNotes.Add(part);
                NotesHeight += part.Height;
                CarriedNotes.Add(part.Rest());
            }
            else
            {
                CarriedNotes.Add(slice);
            }

            for (var j = i + 1; j < carried.Count; j++)
            {
                CarriedNotes.Add(carried[j]);
            }

            break;
        }
    }

    /// <summary>Draws the lines between the columns of a band that were filled.</summary>
    /// <param name="region">The band.</param>
    /// <param name="lowest">The y of the bottom of the lowest column.</param>
    private void DrawRules(ColumnRegion region, float lowest)
    {
        if (region.Columns.Rule is not { } rule || lowest >= region.Top)
        {
            return;
        }

        var pen = new PdfPen(rule.Color, rule.Width);
        for (var i = 1; i <= region.Index && i < region.Count; i++)
        {
            var x = PageLeft + DrawCommand.Between(region.Offsets[i - 1] + region.Widths[i - 1], region.Offsets[i]);
            Page.Commands.Add(new StrokeCommand(null, PdfArtifactKind.Layout, pen, new(x, region.Top), new(x, lowest)));
        }
    }
}
