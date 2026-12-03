// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>An item that is kept on the same page as the start of the next one, such as a figure above its caption.</summary>
[DebuggerDisplay("KeepWithNextFlow")]
internal sealed class KeepWithNextFlow : Flowable
{
    /// <summary>The item.</summary>
    private readonly Flowable _inner;

    /// <summary>Initializes a new instance of the <see cref="KeepWithNextFlow"/> class.</summary>
    /// <param name="inner">The item.</param>
    internal KeepWithNextFlow(Flowable inner)
    {
        _inner = inner;
        Block = inner.Block;
    }

    /// <inheritdoc/>
    internal override float SpaceBefore => _inner.SpaceBefore;

    /// <inheritdoc/>
    internal override float SpaceAfter => _inner.SpaceAfter;

    /// <inheritdoc/>
    internal override bool KeepWithNext => true;

    /// <inheritdoc/>
    internal override bool PageBreakBefore => _inner.PageBreakBefore;

    /// <inheritdoc/>
    internal override StructNode? Node => _inner.Node;

    /// <inheritdoc/>
    internal override PdfCanvasBox? PlacedBounds => _inner.PlacedBounds;

    /// <inheritdoc/>
    internal override float MeasureStart(FlowCursor cursor) => _inner.MeasureStart(cursor);

    /// <inheritdoc/>
    internal override PlaceResult Place(FlowCursor cursor) => _inner.Place(cursor);
}
