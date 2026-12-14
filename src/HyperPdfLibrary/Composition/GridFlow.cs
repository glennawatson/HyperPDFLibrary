// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A grid placed row group by row group across pages. Its header rows, the heading of the group of rows it is in and any
/// brought-forward row repeat as artifacts at the top of every page it continues on; its footer rows and any carried-forward
/// row repeat as artifacts below the rows of every page it breaks on. A group of rows taller than a page is split between the
/// lines of its cells.
/// </summary>
[DebuggerDisplay("GridFlow: next group {_next}")]
internal sealed class GridFlow : Flowable
{
    /// <summary>Half, for centring.</summary>
    private const float Half = 0.5F;

    /// <summary>The most of a page the rows repeated on every page may take; taller ones leave too little room to repeat.</summary>
    private const float RepeatShare = 0.75F;

    /// <summary>The document and its styles.</summary>
    private readonly LayoutEnv _env;

    /// <summary>The grid.</summary>
    private readonly PdfGrid _grid;

    /// <summary>Where the grid is: its indent and structure parent.</summary>
    private readonly FlattenScope _scope;

    /// <summary>The heading rows laid out as artifacts for repeating, by row.</summary>
    private readonly Dictionary<int, GridLayout> _headings = [];

    /// <summary>The grid laid out, once its width is known.</summary>
    private GridLayout? _layout;

    /// <summary>The header rows laid out as artifacts for repeating, or <see langword="null"/> when they are not needed yet.</summary>
    private GridLayout? _repeat;

    /// <summary>The footer rows laid out as artifacts for repeating, or <see langword="null"/> when they are not needed yet.</summary>
    private GridLayout? _repeatFooter;

    /// <summary>The room kept at the bottom of a page the table breaks on, once it is worked out.</summary>
    private float? _reserve;

    /// <summary>The height of the rows of each group and every group after it.</summary>
    private float[] _rest = [];

    /// <summary>The widths of the columns.</summary>
    private float[] _widths = [];

    /// <summary>The number of groups of rows that are headers.</summary>
    private int _headerGroups;

    /// <summary>The first group of footer rows, or the number of groups when there are none.</summary>
    private int _footerGroup;

    /// <summary>The height of the header rows.</summary>
    private float _headerHeight;

    /// <summary>Whether rows are repeated at the head and foot of each page the table continues on.</summary>
    private bool _repeats = true;

    /// <summary>The next group of rows to place.</summary>
    private int _next;

    /// <summary>The group taller than a page being drawn in parts, or <see langword="null"/>.</summary>
    private GridGroupSplit? _split;

    /// <summary>The row heading the group of rows being placed, or -1 for none.</summary>
    private int _heading = -1;

    /// <summary>The page the last group was placed on.</summary>
    private PagePlan? _page;

    /// <summary>The table's page the rows are being placed on, counted from 0.</summary>
    private int _pageIndex;

    /// <summary>The first row finished on the current page.</summary>
    private int _pageFirstRow;

    /// <summary>The rows of the last page the table broke on, for the brought-forward row.</summary>
    private PdfGridPageContext? _lastPage;

    /// <summary>The number of groups or parts placed on the current page, counting header groups.</summary>
    private int _placedOnPage;

    /// <summary>Whether a repeated header was drawn on the current page.</summary>
    private bool _headerDrawn;

    /// <summary>Initializes a new instance of the <see cref="GridFlow"/> class.</summary>
    /// <param name="env">The document and its styles.</param>
    /// <param name="grid">The grid.</param>
    /// <param name="scope">Where the grid is: its indent and structure parent.</param>
    internal GridFlow(LayoutEnv env, PdfGrid grid, FlattenScope scope)
    {
        _env = env;
        _grid = grid;
        _scope = scope;
    }

    /// <inheritdoc/>
    internal override float SpaceBefore => _grid.SpaceBefore;

    /// <inheritdoc/>
    internal override float SpaceAfter => _grid.SpaceAfter;

    /// <summary>Gets the number of footer rows, no more than the rows after the headers.</summary>
    private int FooterRowCount => Math.Clamp(_grid.FooterRows, 0, Math.Max(0, _grid.Rows.Count - _grid.HeaderRows));

    /// <inheritdoc/>
    internal override float MeasureStart(FlowCursor cursor)
    {
        var layout = EnsureLayout(cursor);
        var height = 0F;
        for (var i = 0; i <= Math.Min(_headerGroups, layout.Groups.Count - 1); i++)
        {
            height += layout.Groups[i].Height;
        }

        return MathF.Min(height, cursor.Top - cursor.Bottom);
    }

    /// <inheritdoc/>
    internal override PlaceResult Place(FlowCursor cursor)
    {
        var layout = EnsureLayout(cursor);
        if (!ReferenceEquals(_page, cursor.Page))
        {
            StartPage(cursor, layout);
        }

        while (_next < layout.Groups.Count)
        {
            if (PlaceNext(cursor, layout))
            {
                continue;
            }

            EndPage(cursor, layout);
            return PlaceResult.NeedsPage;
        }

        return PlaceResult.Finished;
    }

    /// <summary>Counts the groups of rows that start before a row.</summary>
    /// <param name="layout">The laid out grid.</param>
    /// <param name="row">The row.</param>
    /// <returns>The number of groups.</returns>
    private static int CountGroupsBefore(GridLayout layout, int row)
    {
        var count = 0;
        while (count < layout.Groups.Count && layout.Groups[count].Start < row)
        {
            count++;
        }

        return count;
    }

    /// <summary>Adds up the heights of laid out rows.</summary>
    /// <param name="rows">The rows, or <see langword="null"/> for none.</param>
    /// <returns>The height in points.</returns>
    private static float GetHeight(GridLayout? rows)
    {
        var height = 0F;
        foreach (var row in rows?.RowHeights ?? [])
        {
            height += row;
        }

        return height;
    }

    /// <summary>Lays the grid out the first time it is needed.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The layout.</returns>
    private GridLayout EnsureLayout(FlowCursor cursor)
    {
        if (_layout is { } known)
        {
            return known;
        }

        var available = MathF.Min(_grid.Width ?? cursor.Width, cursor.Width - _scope.Indent);
        _widths = GridColumns.Resolve(_grid.Columns, available);
        var options = PdfTagOptions.Default with { AlternativeText = _grid.Summary };
        var tableNode = _env.CreateNode("Table", _scope.Parent, options);
        var layout = GridLayout.Build(_env, _grid, _widths, _grid.Rows.Count, tableNode, cursor.Artifact);
        _headerGroups = CountGroupsBefore(layout, _grid.HeaderRows);
        _footerGroup = Math.Max(_headerGroups, CountGroupsBefore(layout, _grid.Rows.Count - FooterRowCount));
        _rest = new float[layout.Groups.Count + 1];
        for (var i = layout.Groups.Count - 1; i >= 0; i--)
        {
            _rest[i] = _rest[i + 1] + layout.Groups[i].Height;
        }

        _headerHeight = _rest[0] - _rest[_headerGroups];
        _layout = layout;
        CheckRepeats(cursor);
        return layout;
    }

    /// <summary>Stops repeating rows that would leave a page little or no room for the rows that are not repeated.</summary>
    /// <param name="cursor">The cursor, for the page's height.</param>
    private void CheckRepeats(FlowCursor cursor)
    {
        if (_headerHeight + GetReserve() <= (cursor.PageTop - cursor.PageBottom) * RepeatShare)
        {
            return;
        }

        _repeats = false;
        _headerHeight = 0F;
        _reserve = 0F;
        const string Message = "A table's repeated rows take more than three quarters of a page, so they are not repeated.";
        _env.Report(PdfComposeIssue.OversizedContent, PdfComposeSeverity.Warning, Message, _grid.Id, 0);
    }

    /// <summary>Places the next group of rows, or the next part of a group taller than a page.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="layout">The laid out grid.</param>
    /// <returns><see langword="false"/> when the rest of the table goes on the next page.</returns>
    private bool PlaceNext(FlowCursor cursor, GridLayout layout)
    {
        if (_split is not null)
        {
            return PlacePart(cursor, layout);
        }

        var group = layout.Groups[_next];
        var room = _rest[_next] <= cursor.Remaining ? cursor.Remaining : cursor.Remaining - GetReserve();
        var canForce = _placedOnPage == 0 && (cursor.AtTop || _headerDrawn);
        if (GetNeeded(cursor, layout) <= room || (canForce && group.Height <= room))
        {
            NoteHeadings(group);
            GridPainter.Draw(cursor.Page.Commands, layout, group, GetLeft(cursor, layout), cursor.Y, cursor.Artifact);
            cursor.Y -= group.Height;
            _next++;
            _placedOnPage++;
            return true;
        }

        if (!canForce && group.Height <= GetCapacity(cursor))
        {
            return false;
        }

        NoteHeadings(group);
        _split = new(layout, group);
        return PlacePart(cursor, layout);
    }

    /// <summary>Places the next part of a group taller than a page.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="layout">The laid out grid.</param>
    /// <returns><see langword="false"/> when the rest of the group goes on the next page.</returns>
    private bool PlacePart(FlowCursor cursor, GridLayout layout)
    {
        var split = Required.Value(_split);
        var force = _placedOnPage == 0 && (cursor.AtTop || _headerDrawn);
        var room = cursor.Remaining - GetReserve();

        // A forced part always has some room, so it moves on even where notes or a tall made row have filled the page.
        room = force ? MathF.Max(room, 1F) : room;
        var height = split.DrawPart(cursor.Page.Commands, GetLeft(cursor, layout), cursor.Y, room, force, cursor.Artifact, out var forced);
        if (forced)
        {
            var message = $"A cell of a table holds content taller than the room a page has for it; it was drawn past the bottom of page {cursor.Page.Number + 1}.";
            _env.Report(PdfComposeIssue.OversizedContent, PdfComposeSeverity.Warning, message, _grid.Id, cursor.Page.Number + 1);
        }

        // A group whose last part holds only marks has no height, and is still done.
        if (height > 0F)
        {
            cursor.Y -= height;
            _placedOnPage++;
        }

        if (!split.Finished)
        {
            return false;
        }

        _split = null;
        _next++;
        return true;
    }

    /// <summary>Works out the room the next group needs on this page: with the row after it when it keeps with it, or with its whole group of rows when groups stay together.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="layout">The laid out grid.</param>
    /// <returns>The height in points.</returns>
    private float GetNeeded(FlowCursor cursor, GridLayout layout)
    {
        var group = layout.Groups[_next];
        var last = _grid.Rows[group.End - 1];
        var keeps = (last.KeepWithNext || last.IsGroupHeading) && _next + 1 < _footerGroup;
        var needed = keeps ? group.Height + layout.Groups[_next + 1].Height : group.Height;
        if (!_grid.KeepGroupsTogether || !_grid.Rows[group.Start].IsGroupHeading)
        {
            return needed;
        }

        var end = _next + 1;
        while (end < _footerGroup && !_grid.Rows[layout.Groups[end].Start].IsGroupHeading)
        {
            end++;
        }

        var whole = _rest[_next] - _rest[end];
        return whole <= GetCapacity(cursor) ? whole : needed;
    }

    /// <summary>Gets the most the rows of one page of the table can take: the region's height less the repeated rows.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The height in points.</returns>
    private float GetCapacity(FlowCursor cursor) => cursor.Top - cursor.Bottom - _headerHeight - GetReserve();

    /// <summary>Gets the room kept at the bottom of a page the table breaks on, for the repeated footer rows and the carried-forward row.</summary>
    /// <returns>The height in points.</returns>
    private float GetReserve() => _reserve ??= GetHeight(GetFooterRepeat()) + MeasureCarried();

    /// <summary>Measures the carried-forward row, calling its maker once with the rows of the whole table.</summary>
    /// <returns>The height in points, or 0 when there is none.</returns>
    private float MeasureCarried()
    {
        var context = new PdfGridPageContext(0, _grid.HeaderRows, _grid.Rows.Count - FooterRowCount, _grid.HeaderRows);
        return MakeRow(_grid.CarriedForward, context) is { } row ? GetHeight(BuildRows([row])) : 0F;
    }

    /// <summary>Lays out the footer rows as artifacts when they repeat.</summary>
    /// <returns>The layout, or <see langword="null"/> when no footer repeats.</returns>
    private GridLayout? GetFooterRepeat()
    {
        if (!_grid.RepeatFooterRows || FooterRowCount == 0)
        {
            return null;
        }

        if (_repeatFooter is null)
        {
            var rows = new PdfGridRow[FooterRowCount];
            for (var i = 0; i < rows.Length; i++)
            {
                rows[i] = _grid.Rows[_grid.Rows.Count - FooterRowCount + i];
            }

            _repeatFooter = BuildRows(rows);
        }

        return _repeatFooter;
    }

    /// <summary>Lays rows out as artifacts in the table's columns.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The layout.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private GridLayout BuildRows(PdfGridRow[] rows) =>
        GridLayout.Build(_env.WithoutTags(), _grid with { Rows = rows, HeaderRows = 0, FooterRows = 0 }, _widths, rows.Length, null, PdfArtifactKind.Pagination);

    /// <summary>Calls the caller's maker of a page row.</summary>
    /// <param name="maker">The maker, or <see langword="null"/>.</param>
    /// <param name="context">The rows of the page.</param>
    /// <returns>The row, or <see langword="null"/> when there is no maker or it threw.</returns>
    private PdfGridRow? MakeRow(Func<PdfGridPageContext, PdfGridRow>? maker, PdfGridPageContext context)
    {
        if (maker is null)
        {
            return null;
        }

        try
        {
            return maker(context);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _env.Report(PdfComposeIssue.ComponentFailed, PdfComposeSeverity.Error, $"A table's page row maker threw: {exception.Message}", _grid.Id, 0);
            return null;
        }
    }

    /// <summary>Remembers the heading of the group of rows a group of rows is in.</summary>
    /// <param name="group">The rows being placed.</param>
    private void NoteHeadings(RowGroup group)
    {
        for (var r = group.Start; r < group.End; r++)
        {
            if (_grid.Rows[r].IsGroupHeading)
            {
                _heading = r;
            }
        }

        if (_next + 1 >= _footerGroup)
        {
            _heading = -1;
        }
    }

    /// <summary>Gets the x of the table's left edge, after the indent and alignment.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="layout">The laid out grid.</param>
    /// <returns>The x.</returns>
    private float GetLeft(FlowCursor cursor, GridLayout layout)
    {
        var spare = cursor.Width - _scope.Indent - layout.Width;
        var shift = _grid.Alignment switch
        {
            PdfTextAlignment.Center => spare * Half,
            PdfTextAlignment.Right => spare,
            _ => 0F,
        };
        return cursor.Left + _scope.Indent + MathF.Max(0F, shift);
    }

    /// <summary>Gets the first row not finished yet.</summary>
    /// <param name="layout">The laid out grid.</param>
    /// <returns>The row.</returns>
    private int GetNextRow(GridLayout layout) => _next < layout.Groups.Count ? layout.Groups[_next].Start : _grid.Rows.Count;

    /// <summary>Draws laid out rows as artifacts at the cursor and moves the cursor below them.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="layout">The laid out grid.</param>
    /// <param name="rows">The rows to draw.</param>
    private void DrawRepeat(FlowCursor cursor, GridLayout layout, GridLayout rows)
    {
        foreach (var group in rows.Groups)
        {
            GridPainter.Draw(cursor.Page.Commands, rows, group, GetLeft(cursor, layout), cursor.Y, PdfArtifactKind.Pagination);
            cursor.Y -= group.Height;
        }
    }

    /// <summary>Starts a page: repeats the header rows, the brought-forward row and the group heading when the table continues from an earlier page.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="layout">The laid out grid.</param>
    private void StartPage(FlowCursor cursor, GridLayout layout)
    {
        var continues = _page is not null && _placedOnPage > 0;
        _page = cursor.Page;
        _placedOnPage = 0;
        _headerDrawn = false;
        _pageFirstRow = GetNextRow(layout);
        if (!continues || !_repeats || _next < _headerGroups)
        {
            return;
        }

        _pageIndex++;
        if (_headerGroups > 0)
        {
            _repeat ??= GridLayout.Build(_env.WithoutTags(), _grid, _widths, _grid.HeaderRows, null, PdfArtifactKind.Pagination);
            DrawRepeat(cursor, layout, _repeat);
            _headerDrawn = true;
        }

        if (_lastPage is { } last && MakeRow(_grid.BroughtForward, last) is { } brought)
        {
            DrawRepeat(cursor, layout, BuildRows([brought]));
            _headerDrawn = true;
        }

        RepeatHeading(cursor, layout);
    }

    /// <summary>Draws the heading of the group of rows the page continues, unless the page starts with a heading of its own.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="layout">The laid out grid.</param>
    private void RepeatHeading(FlowCursor cursor, GridLayout layout)
    {
        if (_heading < 0 || _split is not null || _next >= _footerGroup || _grid.Rows[_pageFirstRow].IsGroupHeading)
        {
            return;
        }

        DrawRepeat(cursor, layout, GetHeading(_heading));
        _headerDrawn = true;
    }

    /// <summary>Gets a heading row laid out as an artifact for repeating.</summary>
    /// <param name="row">The heading row.</param>
    /// <returns>The layout.</returns>
    private GridLayout GetHeading(int row)
    {
        ref var layout = ref CollectionsMarshal.GetValueRefOrAddDefault(_headings, row, out _);
        return layout ??= BuildRows([_grid.Rows[row]]);
    }

    /// <summary>Ends a page the table breaks on: draws the carried-forward row and the repeated footer rows below the rows placed.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="layout">The laid out grid.</param>
    private void EndPage(FlowCursor cursor, GridLayout layout)
    {
        if (_placedOnPage == 0 || _next < _headerGroups)
        {
            return;
        }

        var context = new PdfGridPageContext(_pageIndex, _pageFirstRow, GetNextRow(layout), _grid.HeaderRows);
        _lastPage = context;
        if (_repeats && MakeRow(_grid.CarriedForward, context) is { } carried)
        {
            DrawRepeat(cursor, layout, BuildRows([carried]));
        }

        if (!_repeats || _next >= _footerGroup || GetFooterRepeat() is not { } footer)
        {
            return;
        }

        DrawRepeat(cursor, layout, footer);
    }
}
