// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks geometry used to group text runs into rows and columns.</summary>
public sealed class LayoutGeometryFuzzTests
{
    /// <summary>The distance between rows and columns in the regular grid.</summary>
    private const int Spacing = 8;

    /// <summary>Translated rectangles include every edge but exclude points immediately outside the margin.</summary>
    [Test]
    public void MarginsGrowEveryEdge() =>
        Gen.Select(Gen.Short, Gen.Short, Gen.Byte, Gen.Byte).Sample(static (x, y, size, margin) =>
        {
            var box = new PdfViewerRect(x, y, x + size, y + size);
            return LayoutGeometry.Contains(box, x - margin, y - margin, margin)
                && LayoutGeometry.Contains(box, x + size + margin, y + size + margin, margin)
                && !LayoutGeometry.Contains(box, x - margin - 1, y, margin)
                && !LayoutGeometry.Contains(box, x + size + margin + 1, y, margin)
                && !LayoutGeometry.Contains(box, x, y - margin - 1, margin)
                && !LayoutGeometry.Contains(box, x, y + size + margin + 1, margin);
        });

    /// <summary>Grid cells read by row then column, regardless of their input order.</summary>
    [Test]
    public void SortOrdersRowsBeforeColumns() =>
        Gen.Byte.Array[0, Spacing].Sample(static cells =>
        {
            var items = Array.ConvertAll(cells, static cell =>
            {
                var x = cell % Spacing * Spacing;
                var y = cell / Spacing * Spacing;
                return new LayoutItem(new(x, y, x + 1, y + 1), cell, 0, 1);
            });
            LayoutGeometry.SortReading(items);
            return items.Select(static item => item.Index).SequenceEqual(cells.Order().Select(static cell => (int)cell));
        });
}
