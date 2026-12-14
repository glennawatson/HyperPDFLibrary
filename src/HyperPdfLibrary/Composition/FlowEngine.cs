// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>Places a sequence of flowable items at a cursor, starting columns and pages as they fill.</summary>
internal static class FlowEngine
{
    /// <summary>The most pages one item may be spread over, a guard against an item that never places anything.</summary>
    private const int MaximumPagesPerItem = 10_000;

    /// <summary>Places items one after another.</summary>
    /// <param name="items">The items, in order.</param>
    /// <param name="cursor">The cursor, which moves down as items are placed.</param>
    /// <param name="cancellationToken">Cancels the layout between items and pages.</param>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static void Run(List<Flowable> items, FlowCursor cursor, CancellationToken cancellationToken)
    {
        for (var i = 0; i < items.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = items[i];
            ApplyBreaks(item, cursor);
            var columns = cursor.Columns;
            if (item.Block is { SpanColumns: true } && cursor.CanPage && columns is { Count: > 1 })
            {
                PlaceAcrossColumns(items, i, cursor, columns, cancellationToken);
                continue;
            }

            Place(items, i, cursor, cancellationToken);
        }
    }

    /// <summary>Starts the page or column an item asks to start on.</summary>
    /// <param name="item">The item.</param>
    /// <param name="cursor">The cursor.</param>
    private static void ApplyBreaks(Flowable item, FlowCursor cursor)
    {
        if (!cursor.CanPage)
        {
            return;
        }

        if (item.PageBreakBefore && !cursor.AtPageTop)
        {
            cursor.BreakPage();
        }
    }

    /// <summary>Places an item that crosses the columns: the columns above it are balanced, and start again below it.</summary>
    /// <param name="items">The items.</param>
    /// <param name="index">The place of the item.</param>
    /// <param name="cursor">The cursor.</param>
    /// <param name="columns">The columns the section is in.</param>
    /// <param name="cancellationToken">Cancels the layout between pages.</param>
    private static void PlaceAcrossColumns(List<Flowable> items, int index, FlowCursor cursor, PdfColumns columns, CancellationToken cancellationToken)
    {
        cursor.EndRegion(cursor.Region is not null);
        cursor.Columns = null;
        cursor.StartRegion(cursor.Y);
        Place(items, index, cursor, cancellationToken);
        cursor.EndRegion(false);
        cursor.Columns = columns;
        cursor.StartRegion(cursor.Y - items[index].SpaceAfter);
    }

    /// <summary>Places one item with its spacing, after keeping it with what follows.</summary>
    /// <param name="items">The items.</param>
    /// <param name="index">The place of the item.</param>
    /// <param name="cursor">The cursor.</param>
    /// <param name="cancellationToken">Cancels the layout between pages.</param>
    private static void Place(List<Flowable> items, int index, FlowCursor cursor, CancellationToken cancellationToken)
    {
        var item = items[index];
        if (item.KeepWithNext && cursor.CanPage)
        {
            KeepWithFollowing(items, index, cursor);
        }

        cursor.ApplySpace(item.SpaceBefore);
        PlaceWhole(item, cursor, cancellationToken);
        cursor.PendingSpace = item.SpaceAfter;
    }

    /// <summary>Starts a new page when an item that stays with what follows would be left at the foot of a page without its follower.</summary>
    /// <param name="items">The items.</param>
    /// <param name="index">The place of the item.</param>
    /// <param name="cursor">The cursor.</param>
    private static void KeepWithFollowing(List<Flowable> items, int index, FlowCursor cursor)
    {
        var height = 0F;
        var end = index;
        while (true)
        {
            height += items[end].MeasureStart(cursor) + (end > index ? items[end].SpaceBefore : 0F);
            if (!items[end].KeepWithNext || end + 1 >= items.Count)
            {
                break;
            }

            end++;
        }

        if (!cursor.AtTop && height > cursor.Remaining && height <= cursor.Top - cursor.BottomBase)
        {
            cursor.NewPage();
        }
    }

    /// <summary>Places an item, starting new columns and pages until all of it is placed.</summary>
    /// <param name="item">The item.</param>
    /// <param name="cursor">The cursor.</param>
    /// <param name="cancellationToken">Cancels the layout between pages.</param>
    /// <exception cref="InvalidOperationException">The item cannot be placed.</exception>
    private static void PlaceWhole(Flowable item, FlowCursor cursor, CancellationToken cancellationToken)
    {
        var first = true;
        for (var pages = 0; pages <= MaximumPagesPerItem; pages++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = cursor.Page;
            var start = page.Commands.Count;
            var top = cursor.Y;
            var result = item.Place(cursor);
            Record(item, cursor, page, start, top, first);
            first &= page.Commands.Count == start;
            if (result == PlaceResult.Finished)
            {
                return;
            }

            cursor.NewPage();
        }

        throw new InvalidOperationException("An item could not be placed on any page.");
    }

    /// <summary>Records what one placement of an item drew: the place of a named block, its layer and its associated files.</summary>
    /// <param name="item">The item.</param>
    /// <param name="cursor">The cursor.</param>
    /// <param name="page">The page the item was placed on.</param>
    /// <param name="start">The first command the placement added.</param>
    /// <param name="top">The y of the cursor before the placement.</param>
    /// <param name="first">Whether nothing of the item was drawn before.</param>
    private static void Record(Flowable item, FlowCursor cursor, PagePlan page, int start, float top, bool first)
    {
        if (item.Block is not { } block || page.Commands.Count == start)
        {
            return;
        }

        if (block.Id is { } id)
        {
            RecordPlace(item, cursor, page, start, top, first, id);
        }

        if (block.Layer is { } layer)
        {
            WrapInLayer(cursor, page, start, block, layer);
        }

        if (first && block.AssociatedFiles.Count > 0)
        {
            page.Commands.Add(new AssociatedFileCommand(item.Node, block.AssociatedFiles));
        }
    }

    /// <summary>Records where a named block landed, and names the place its first piece starts so links can go to it.</summary>
    /// <param name="item">The item.</param>
    /// <param name="cursor">The cursor.</param>
    /// <param name="page">The page the item was placed on.</param>
    /// <param name="start">The first command the placement added.</param>
    /// <param name="top">The y of the cursor before the placement.</param>
    /// <param name="first">Whether nothing of the item was drawn before.</param>
    /// <param name="id">The block's id.</param>
    private static void RecordPlace(Flowable item, FlowCursor cursor, PagePlan page, int start, float top, bool first, string id)
    {
        if (cursor.CanPage)
        {
            var bounds = item.PlacedBounds ?? new PdfCanvasBox(cursor.Left, cursor.Y, cursor.Width, top - cursor.Y);
            cursor.Env.Shared.AddFragment(id, page.Number, bounds);
        }

        if (first && !item.OwnsTarget)
        {
            page.Commands.Insert(start, new DestinationCommand(id, cursor.Left, top) { Text = item.TargetText });
        }
    }

    /// <summary>Puts what a placement drew on a block's layer, or reports a layer the composition does not define.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <param name="page">The page.</param>
    /// <param name="start">The first command the placement added.</param>
    /// <param name="block">The block.</param>
    /// <param name="layer">The layer's name.</param>
    private static void WrapInLayer(FlowCursor cursor, PagePlan page, int start, PdfBlock block, string layer)
    {
        if (!IsKnownLayer(cursor.Env.Document, layer))
        {
            var message = $"A block is on the layer '{layer}', which the composition does not define, so it is always shown.";
            cursor.Env.Report(PdfComposeIssue.General, PdfComposeSeverity.Error, message, block.Id, page.Number);
            return;
        }

        page.Commands.Insert(start, new LayerCommand(layer, true));
        page.Commands.Add(new LayerCommand(layer, false));
    }

    /// <summary>Determines whether the composition defines a layer.</summary>
    /// <param name="document">The composition.</param>
    /// <param name="name">The layer's name.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool IsKnownLayer(PdfComposition document, string name)
    {
        foreach (var definition in document.Layers)
        {
            if (string.Equals(definition.Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
