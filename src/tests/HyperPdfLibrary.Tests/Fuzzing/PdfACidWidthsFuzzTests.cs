// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks precedence of single glyph widths, overlapping CID ranges and the default width.</summary>
public sealed class PdfACidWidthsFuzzTests
{
    /// <summary>The test font dictionary's object number.</summary>
    private const int Font = 4;

    /// <summary>Earlier ranges win, explicit width arrays supersede ranges, and broken entries never create phantom widths.</summary>
    [Test]
    public void ExplicitWidthsOverrideTheFirstMatchingRange() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.OneOf("bad", "18 20 null", "19", string.Empty)).Sample(static (single, range, suffix) =>
        {
            var dictionary = string.Create(CultureInfo.InvariantCulture, $"<< /DW 1 /W [1 8 {range} 1 12 17 3 [null {single}] 0 true {suffix}] >>");
            using var doc = StructureDocuments.Open(string.Empty, dictionary);
            var widths = new PdfACidWidths(StructureDocuments.Dictionary(doc, Font));
            const int hole = 3;
            const int individual = 4;
            const int overlap = 8;
            const int secondRange = 12;
            const int secondWidth = 17;
            return Math.Abs(widths.Width(0) - 1) < double.Epsilon && Math.Abs(widths.Width(hole) - range) < double.Epsilon
                && Math.Abs(widths.Width(individual) - single) < double.Epsilon && Math.Abs(widths.Width(overlap) - range) < double.Epsilon
                && Math.Abs(widths.Width(secondRange) - secondWidth) < double.Epsilon && Math.Abs(widths.Width(secondRange + 1) - 1) < double.Epsilon;
        });
}
