// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A group of rows taller than a page, drawn in parts. Each part boxes every cell it shows and takes, from each cell, the content
/// that fits below what earlier parts drew, so a line of text is never cut between pages. Content stays under its cell's
/// structure node, so a tagged cell reads as one cell over every page.
/// </summary>
[DebuggerDisplay("GridGroupSplit: rows {_group.Start}..{_group.End}, {_offset} pt drawn")]
internal sealed class GridGroupSplit
{
    /// <summary>The rows being split.</summary>
    private readonly RowGroup _group;

    /// <summary>The cells that start in the group.</summary>
    private readonly List<GridCellLayout> _cells = [];

    /// <summary>The distance from the group's top to the top of each cell.</summary>
    private readonly List<float> _tops = [];

    /// <summary>The distance from the group's top to the bottom of each cell.</summary>
    private readonly List<float> _bottoms = [];

    /// <summary>How far into each cell's content earlier parts drew.</summary>
    private readonly List<float> _consumed = [];

    /// <summary>Which of each cell's commands earlier parts drew.</summary>
    private readonly List<bool[]> _taken = [];

    /// <summary>How much of the group's height earlier parts covered.</summary>
    private float _offset;

    /// <summary>Initializes a new instance of the <see cref="GridGroupSplit"/> class.</summary>
    /// <param name="layout">The laid out grid.</param>
    /// <param name="group">The rows to split.</param>
    internal GridGroupSplit(GridLayout layout, RowGroup group)
    {
        _group = group;
        foreach (var cell in layout.Cells)
        {
            if (cell.Slot.Row < group.Start || cell.Slot.Row >= group.End)
            {
                continue;
            }

            _cells.Add(cell);
            var top = SumHeights(layout.RowHeights, group.Start, cell.Slot.Row);
            _tops.Add(top);
            _bottoms.Add(top + SumHeights(layout.RowHeights, cell.Slot.Row, Math.Min(cell.Slot.Row + cell.Slot.RowSpan, group.End)));
            _consumed.Add(0F);
            _taken.Add(new bool[cell.Content.Commands.Count]);
        }
    }

    /// <summary>Gets a value indicating whether every cell's content is drawn.</summary>
    internal bool Finished { get; private set; }

    /// <summary>Gets how far below a stack's top a command's top is.</summary>
    /// <param name="command">The command.</param>
    /// <returns>The depth in points; 0 for a command with no place.</returns>
    internal static float Top(DrawCommand command) => float.IsNaN(command.High) ? 0F : -command.High;

    /// <summary>Draws the next part of the group.</summary>
    /// <param name="sink">Where the commands go.</param>
    /// <param name="left">The x of the table's left edge.</param>
    /// <param name="top">The y of the top of the part.</param>
    /// <param name="room">The height the part may take.</param>
    /// <param name="force">Whether the part must draw something even when nothing fits, as at the top of an empty page.</param>
    /// <param name="artifact">The kind of artifact that shading and borders are drawn as.</param>
    /// <param name="forced">Set when content taller than the room had to be drawn anyway.</param>
    /// <returns>The height the part took, or 0 when nothing fitted and nothing was drawn.</returns>
    internal float DrawPart(List<DrawCommand> sink, float left, float top, float room, bool force, PdfArtifactKind artifact, out bool forced)
    {
        forced = false;
        var picks = new List<int>[_cells.Count];
        var any = false;
        for (var i = 0; i < _cells.Count; i++)
        {
            picks[i] = Pick(i, room);
            any |= picks[i].Count > 0;
        }

        if (!any && !force)
        {
            return 0F;
        }

        if (!any)
        {
            ForceFirst(picks, room);
            forced = true;
        }

        var height = Measure(picks, room);
        for (var i = 0; i < _cells.Count; i++)
        {
            DrawCell(sink, i, picks[i], left, top, height, artifact);
        }

        _offset = GetNextOffset(height, room);
        return height;
    }

    /// <summary>Adds up the heights of some rows.</summary>
    /// <param name="heights">The height of each row.</param>
    /// <param name="from">The first row.</param>
    /// <param name="to">The place after the last row.</param>
    /// <returns>The height in points.</returns>
    private static float SumHeights(float[] heights, int from, int to)
    {
        var height = 0F;
        for (var r = from; r < to; r++)
        {
            height += heights[r];
        }

        return height;
    }

    /// <summary>Gets how far below a stack's top a command's bottom is.</summary>
    /// <param name="command">The command.</param>
    /// <returns>The depth in points; 0 for a command with no place.</returns>
    private static float Bottom(DrawCommand command) => float.IsNaN(command.Low) ? 0F : -command.Low;

    /// <summary>Works out how far down the rows the next part starts.</summary>
    /// <param name="height">The height of this part.</param>
    /// <param name="room">The room a part has.</param>
    /// <returns>The offset from the top of the rows.</returns>
    private float GetNextOffset(float height, float room)
    {
        var next = _offset + height;
        var earliest = float.MaxValue;
        for (var i = 0; i < _cells.Count; i++)
        {
            if (FirstLeft(i) >= 0)
            {
                earliest = MathF.Min(earliest, _tops[i]);
            }
        }

        // Rows can be of any height. Where the content still to draw is more than a whole part further down, the parts
        // between would be blank pages without number, so the next part starts at that content.
        return !Finished && earliest - next > room ? earliest : next;
    }

    /// <summary>Gets the room above a cell's content in this part: the part of the cell above it, its top border and padding.</summary>
    /// <param name="index">The cell.</param>
    /// <returns>The distance from the part's top to where the content starts.</returns>
    private float GetOrigin(int index)
    {
        var cell = _cells[index];
        return MathF.Max(0F, _tops[index] - _offset) + cell.BorderInsets.Top + cell.Padding.Top;
    }

    /// <summary>Gets the room below a cell's content: its bottom padding and border.</summary>
    /// <param name="index">The cell.</param>
    /// <returns>The height in points.</returns>
    private float GetFoot(int index) => _cells[index].Padding.Bottom + _cells[index].BorderInsets.Bottom;

    /// <summary>Picks the commands of a cell that fit in a part.</summary>
    /// <param name="index">The cell.</param>
    /// <param name="room">The height of the part.</param>
    /// <returns>The indices of the commands.</returns>
    private List<int> Pick(int index, float room)
    {
        var picks = new List<int>();
        if (_tops[index] - _offset >= room)
        {
            return picks;
        }

        var commands = _cells[index].Content.Commands;
        var limit = room - GetOrigin(index) - GetFoot(index) + _consumed[index];
        var taken = _taken[index];
        for (var c = 0; c < commands.Count; c++)
        {
            if (!taken[c] && Bottom(commands[c]) <= limit)
            {
                picks.Add(c);
            }
        }

        return picks;
    }

    /// <summary>Takes the first command left in each cell that has any, for content taller than a page.</summary>
    /// <param name="picks">The picks to fill.</param>
    /// <param name="room">The height of the part.</param>
    private void ForceFirst(List<int>[] picks, float room)
    {
        for (var i = 0; i < _cells.Count; i++)
        {
            if (_tops[i] - _offset >= room)
            {
                continue;
            }

            var first = FirstLeft(i);
            if (first >= 0)
            {
                picks[i].Add(first);
            }
        }
    }

    /// <summary>Finds the highest command of a cell not drawn yet.</summary>
    /// <param name="index">The cell.</param>
    /// <returns>The command's index, or -1 when every command is drawn.</returns>
    private int FirstLeft(int index)
    {
        var commands = _cells[index].Content.Commands;
        var best = -1;
        for (var c = 0; c < commands.Count; c++)
        {
            if (!_taken[index][c] && (best < 0 || Top(commands[c]) < Top(commands[best])))
            {
                best = c;
            }
        }

        return best;
    }

    /// <summary>Works out the height of a part and whether it is the last.</summary>
    /// <param name="picks">The commands each cell draws in the part.</param>
    /// <param name="room">The height the part may take.</param>
    /// <returns>The height of the part.</returns>
    private float Measure(List<int>[] picks, float room)
    {
        var needed = 0F;
        var done = true;
        for (var i = 0; i < _cells.Count; i++)
        {
            var commands = _cells[i].Content.Commands;
            var deepest = _consumed[i];
            foreach (var c in picks[i])
            {
                _taken[i][c] = true;
                deepest = MathF.Max(deepest, Bottom(commands[c]));
            }

            done &= FirstLeft(i) < 0;

            // A cell that starts below the part's room waits for a later part, so it must not stretch this one past the page.
            if (_tops[i] - _offset < room)
            {
                needed = MathF.Max(needed, GetOrigin(i) + (deepest - _consumed[i]) + GetFoot(i));
            }
        }

        Finished = done;
        return done ? MathF.Max(needed, MathF.Min(_group.Height - _offset, room)) : MathF.Max(needed, room);
    }

    /// <summary>Draws one cell's part: its shading, the content picked for the part and its borders.</summary>
    /// <param name="sink">Where the commands go.</param>
    /// <param name="index">The cell.</param>
    /// <param name="picks">The commands to draw.</param>
    /// <param name="left">The x of the table's left edge.</param>
    /// <param name="top">The y of the top of the part.</param>
    /// <param name="height">The height of the part.</param>
    /// <param name="artifact">The kind of artifact that shading and borders are drawn as.</param>
    private void DrawCell(List<DrawCommand> sink, int index, List<int> picks, float left, float top, float height, PdfArtifactKind artifact)
    {
        var start = _tops[index] - _offset;
        if (start >= height)
        {
            return;
        }

        var cell = _cells[index];
        var cellTop = top - MathF.Max(0F, start);
        var end = GetEnd(index, picks, height);
        var box = new PdfCanvasBox(left + cell.X, top - end, cell.Width, cellTop - (top - end));
        if (cell.Shading is { } shading)
        {
            sink.Add(new FillCommand(null, PdfArtifactKind.Background, box, shading));
        }

        var x = box.X + cell.BorderInsets.Left + cell.Padding.Left;
        var y = top - GetOrigin(index) + _consumed[index];
        var commands = cell.Content.Commands;
        foreach (var c in picks)
        {
            sink.Add(commands[c].Offset(x, y));
        }

        _consumed[index] = NextStart(index);
        BorderDrawer.Draw(sink, cell.Borders, box, artifact);
    }

    /// <summary>
    /// Works out how far below the part's top a cell's box ends: the part's bottom while the cell has content left, and otherwise
    /// the cell's own bottom row, so cells in different rows of the group do not overlap.
    /// </summary>
    /// <param name="index">The cell.</param>
    /// <param name="picks">The commands the cell draws in the part.</param>
    /// <param name="height">The height of the part.</param>
    /// <returns>The distance in points.</returns>
    private float GetEnd(int index, List<int> picks, float height)
    {
        if (FirstLeft(index) >= 0)
        {
            return height;
        }

        var deepest = _consumed[index];
        foreach (var c in picks)
        {
            deepest = MathF.Max(deepest, Bottom(_cells[index].Content.Commands[c]));
        }

        var content = GetOrigin(index) + (deepest - _consumed[index]) + GetFoot(index);
        return MathF.Min(height, MathF.Max(_bottoms[index] - _offset, content));
    }

    /// <summary>Finds where the next part of a cell's content starts: the top of its highest command not drawn yet.</summary>
    /// <param name="index">The cell.</param>
    /// <returns>The depth into the content.</returns>
    private float NextStart(int index)
    {
        var first = FirstLeft(index);
        return first < 0 ? _consumed[index] : MathF.Max(_consumed[index], Top(_cells[index].Content.Commands[first]));
    }
}
