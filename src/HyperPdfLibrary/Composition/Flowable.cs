// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>Something laid out from top to bottom and across pages: a paragraph, a rule, a figure, a table or a page break.</summary>
[DebuggerDisplay("Flowable")]
internal abstract class Flowable
{
    /// <summary>Gets the space in points the item wants above it.</summary>
    internal virtual float SpaceBefore => 0F;

    /// <summary>Gets the space in points the item leaves below it.</summary>
    internal virtual float SpaceAfter => 0F;

    /// <summary>Gets a value indicating whether the item must stay on the same page as the start of the next one.</summary>
    internal virtual bool KeepWithNext => false;

    /// <summary>Gets a value indicating whether the item starts a new page.</summary>
    internal virtual bool PageBreakBefore => false;

    /// <summary>Gets a value indicating whether the item starts a new column, or a new page outside columns.</summary>
    internal virtual bool ColumnBreakBefore => false;

    /// <summary>Gets or sets the block the item was made from, whose id, layer, columns and files apply to it.</summary>
    internal PdfBlock? Block { get; set; }

    /// <summary>Gets the structure node of the item, once it is laid out, or <see langword="null"/> when it has none.</summary>
    internal virtual StructNode? Node => null;

    /// <summary>Gets a value indicating whether the item names its own place for its block's id, so the engine does not add one.</summary>
    internal virtual bool OwnsTarget => false;

    /// <summary>Gets the text cross-references to the item's block show, or <see langword="null"/>.</summary>
    internal virtual string? TargetText => null;

    /// <summary>Gets the area the item took the last time it was placed, when that is not the band between where the cursor was and where it is now, such as a floating frame's box.</summary>
    internal virtual PdfCanvasBox? PlacedBounds => null;

    /// <summary>Measures the part of the item that must fit on a page with what it is kept with: its first lines, or all of it when it cannot split.</summary>
    /// <param name="cursor">The cursor the item will be placed at.</param>
    /// <returns>The height in points, without spacing.</returns>
    internal abstract float MeasureStart(FlowCursor cursor);

    /// <summary>Places as much of the item as fits at the cursor and moves the cursor down.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>
    /// <see cref="PlaceResult.Finished"/> when all the item is placed, or <see cref="PlaceResult.NeedsPage"/> when the rest
    /// needs a new page. At the top of a page the item always places something.
    /// </returns>
    internal abstract PlaceResult Place(FlowCursor cursor);
}
