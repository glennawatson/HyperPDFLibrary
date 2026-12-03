// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A column break: it takes no room and makes the next item start a new column.</summary>
[DebuggerDisplay("ColumnBreakFlow")]
internal sealed class ColumnBreakFlow : Flowable
{
    /// <summary>Whether the break has moved the cursor.</summary>
    private bool _done;

    /// <inheritdoc/>
    internal override float MeasureStart(FlowCursor cursor) => 0F;

    /// <inheritdoc/>
    internal override PlaceResult Place(FlowCursor cursor)
    {
        if (_done || cursor.AtTop || !cursor.CanPage)
        {
            return PlaceResult.Finished;
        }

        _done = true;
        return PlaceResult.NeedsPage;
    }
}
