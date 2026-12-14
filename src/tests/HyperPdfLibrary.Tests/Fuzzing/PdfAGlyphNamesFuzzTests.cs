// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks whether glyph names have an exact Adobe Glyph List entry.</summary>
public sealed class PdfAGlyphNamesFuzzTests
{
    /// <summary>The missing glyph represents zero. A long, unknown name is neither listed nor mapped.</summary>
    [Test]
    public void LongGlyphNamesAreNotTruncatedToKnownNames() =>
        Gen.Select(Gen.Byte, Gen.OneOf("A", PdfAEncodingTables.Notdef, "unknown")).Sample(static (length, prefix) =>
        {
            var name = prefix + new string('x', length);
            var expected = name switch { "A" => "A", PdfAEncodingTables.Notdef => "\0", _ => null };
            return PdfAGlyphNames.IsListed(name) == (expected is not null) && PdfAGlyphNames.Text(name) == expected
                && PdfAGlyphNames.FirstCodePoint(name) == (expected is null ? -1 : expected[0])
                && PdfAGlyphNames.IsListed(PdfAEncodingTables.Notdef) && PdfAGlyphNames.Text(PdfAEncodingTables.Notdef) == "\0" && PdfAGlyphNames.FirstCodePoint(PdfAEncodingTables.Notdef) == 0;
        });
}
