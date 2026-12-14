// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the advance widths of glyphs at the ends of a TrueType metrics table.</summary>
public sealed class PdfATrueTypeTablesFuzzTests
{
    /// <summary>The last long metric repeats up to the glyph count. Outside the font, the first advance applies. No metrics gives zero.</summary>
    [Test]
    public void SharedAdvanceStopsAtTheFontBoundary() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (first, last, empty) =>
        {
            const int units = 1000;
            const int glyphs = 4;
            var tables = new PdfATrueTypeTables(units, empty ? [] : [first, last], glyphs, null, []);
            return (int)tables.Width(glyphs - 1) == (empty ? 0 : last) && (int)tables.Width(glyphs) == (empty ? 0 : first);
        });
}
