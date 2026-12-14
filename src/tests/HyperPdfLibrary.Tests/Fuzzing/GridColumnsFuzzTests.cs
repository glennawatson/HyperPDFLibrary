// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the relative widths of grid columns do not depend on the magnitude of their weights.</summary>
public sealed class GridColumnsFuzzTests
{
    /// <summary>Two equally weighted columns divide the width equally even when their weight sum overflows a float.</summary>
    [Test]
    public void EqualColumnsDivideTheAvailableWidth() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (side, fixedWidth, mixed) =>
        {
            const int Pair = 2;
            var column = fixedWidth ? PdfGridColumn.Fixed(float.MaxValue) : PdfGridColumn.Star(float.MaxValue);
            var available = side + 1F;
            var equal = GridColumns.Resolve([column, column], available);
            var first = mixed ? PdfGridColumn.Fixed(available) : PdfGridColumn.Fixed(float.MaxValue);
            var remaining = GridColumns.Resolve([first, PdfGridColumn.Star(1)], available);
            return equal.AsSpan().SequenceEqual([available / Pair, available / Pair]) && remaining.AsSpan().SequenceEqual([first.Value, 0])
                && GridColumns.Resolve([PdfGridColumn.Fixed(1)], available).AsSpan().SequenceEqual([1F]);
        });

    /// <summary>Both kinds of column reject zero, negative and nonfinite widths, and a grid requires at least one column.</summary>
    [Test]
    public void InvalidColumnsDoNotProduceWidths() =>
        Gen.Select(Gen.OneOf(0F, -1F, float.NaN, float.PositiveInfinity), Gen.Bool, Gen.Bool).Sample(static (value, fixedWidth, empty) =>
        {
            var column = fixedWidth ? PdfGridColumn.Fixed(value) : PdfGridColumn.Star(value);
            try
            {
                _ = GridColumns.Resolve(empty ? [] : [column], 1);
                return false;
            }
            catch (ArgumentException ex)
            {
                return ex.ParamName == "columns";
            }
        });
}
