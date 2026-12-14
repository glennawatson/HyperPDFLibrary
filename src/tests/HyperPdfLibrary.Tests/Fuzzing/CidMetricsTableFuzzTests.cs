// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks first-match CID ranges, individual widths, vertical triples and recovery from incomplete entries.</summary>
public sealed class CidMetricsTableFuzzTests
{
    /// <summary>Individual widths override later ranges, and an incomplete trailing entry does not remove the widths before it.</summary>
    [Test]
    public void OverlappingWidthsUseTheFirstEntry() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (first, width, damaged) =>
    {
        var start = first + 1;
        var cid = PdfValue.FromInteger(start);
        using var store = FixTestHelpers.Store();
        var array = new PdfArray(damaged ? store : null);
        if (damaged)
        {
            array.Add(FixTestHelpers.Numbers(width));
        }

        array.Add(cid);
        array.Add(PdfValue.FromBoolean(false));
        array.Add(FixTestHelpers.Numbers(width, width + 1));
        array.Add(cid);
        array.Add(PdfValue.FromInteger(start + sizeof(ushort)));
        array.Add(PdfValue.FromInteger(-width));
        array.Add(cid);
        var table = CidMetricsTable.ReadWidths(array);
        return table.TryGetAdvance(start, out var one) && FuzzInputs.Near(one, width) && table.TryGetAdvance(start + 1, out var two) && FuzzInputs.Near(two, width + 1)
            && table.TryGetAdvance(start + sizeof(ushort), out var three) && FuzzInputs.Near(three, -width)
            && !table.TryGetAdvance(first, out _) && !table.TryGetAdvance(-1, out _) && !table.TryGetVertical(start, out _)
            && ReferenceEquals(CidMetricsTable.ReadWidths(null), CidMetricsTable.ReadVertical(null));
    });

    /// <summary>Runs of triples preserve both origins, skip incomplete triples and ignore CIDs outside the supported range.</summary>
    [Test]
    public void VerticalTriplesPreserveOrigins() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (width, x, y) =>
    {
        var array = new PdfArray(null);
        array.Add(PdfValue.FromInteger(-1));
        array.Add(FixTestHelpers.Numbers(-1, 0, 0, -width, x, y, 1));
        array.Add(PdfValue.FromInteger(1));
        array.Add(PdfValue.FromInteger(1));
        array.Add(PdfValue.FromInteger(width));
        array.Add(PdfValue.FromInteger(y));
        array.Add(PdfValue.FromInteger(x));
        array.Add(PdfValue.FromInteger(long.MaxValue));
        array.Add(FixTestHelpers.Numbers(-width, x, y));
        var table = CidMetricsTable.ReadVertical(array);
        return table.TryGetVertical(0, out var first) && first == new CidMetric(0, 0, -width, x, y)
            && table.TryGetVertical(1, out var last) && last == new CidMetric(1, 1, width, y, x)
            && !table.TryGetVertical(ushort.MaxValue, out _) && !table.TryGetVertical(int.MaxValue, out _);
    });
}
