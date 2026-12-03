// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Items made when they are first needed, once the width they are laid out in and the values of the pass before are known, and
/// placed one after another: the entries of a table of contents or the notes of an endnote list.
/// </summary>
[DebuggerDisplay("CompositeFlow: {_index}")]
internal sealed class CompositeFlow : Flowable
{
    /// <summary>Makes the items.</summary>
    private readonly Func<FlowCursor, List<Flowable>> _build;

    /// <summary>The structure node of the group, or <see langword="null"/>.</summary>
    private readonly StructNode? _node;

    /// <summary>The items, once made.</summary>
    private List<Flowable>? _items;

    /// <summary>The item being placed.</summary>
    private int _index;

    /// <summary>Whether the item being placed has started, so its space and breaks are applied once.</summary>
    private bool _started;

    /// <summary>Initializes a new instance of the <see cref="CompositeFlow"/> class.</summary>
    /// <param name="build">Makes the items.</param>
    /// <param name="node">The structure node of the group, or <see langword="null"/>.</param>
    internal CompositeFlow(Func<FlowCursor, List<Flowable>> build, StructNode? node)
    {
        _build = build;
        _node = node;
    }

    /// <inheritdoc/>
    internal override StructNode? Node => _node;

    /// <inheritdoc/>
    internal override float MeasureStart(FlowCursor cursor)
    {
        var items = Ensure(cursor);
        return _index < items.Count ? items[_index].MeasureStart(cursor) : 0F;
    }

    /// <inheritdoc/>
    internal override PlaceResult Place(FlowCursor cursor)
    {
        var items = Ensure(cursor);
        while (_index < items.Count)
        {
            var item = items[_index];
            if (!_started)
            {
                if (MustMove(items, cursor))
                {
                    return PlaceResult.NeedsPage;
                }

                cursor.ApplySpace(item.SpaceBefore);
                _started = true;
            }

            if (item.Place(cursor) == PlaceResult.NeedsPage)
            {
                return PlaceResult.NeedsPage;
            }

            cursor.PendingSpace = item.SpaceAfter;
            _index++;
            _started = false;
        }

        return PlaceResult.Finished;
    }

    /// <summary>Determines whether the next item must start on a new page: it breaks the page, or it would be left at the foot without the item it stays with.</summary>
    /// <param name="items">The items.</param>
    /// <param name="cursor">The cursor.</param>
    /// <returns><see langword="true"/> to start a new page first.</returns>
    private bool MustMove(List<Flowable> items, FlowCursor cursor)
    {
        var item = items[_index];
        if (!cursor.CanPage)
        {
            return false;
        }

        if (item.PageBreakBefore && !cursor.AtPageTop)
        {
            return true;
        }

        return item.KeepWithNext && _index + 1 < items.Count && !cursor.AtTop && item.MeasureStart(cursor) + items[_index + 1].MeasureStart(cursor) > cursor.Remaining;
    }

    /// <summary>Makes the items the first time they are needed.</summary>
    /// <param name="cursor">The cursor they will be placed at.</param>
    /// <returns>The items.</returns>
    private List<Flowable> Ensure(FlowCursor cursor) => _items ??= _build(cursor);
}
