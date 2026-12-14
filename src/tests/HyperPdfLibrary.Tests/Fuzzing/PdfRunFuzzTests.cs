// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the text and character-format overrides produced by the run constructors.</summary>
public sealed class PdfRunFuzzTests
{
    /// <summary>Each constructor sets just its own override and leaves the text and named style independent.</summary>
    [Test]
    public void FormattingDoesNotChangeText() =>
        Gen.Select(Gen.String, Gen.String).Sample(static (text, style) =>
        {
            var plain = new PdfRun(text) { Style = style };
            return plain.Text == text && plain.Style == style && plain.Format is null
                && PdfRun.Bold(text) == new PdfRun(text) { Format = new() { Bold = true } }
                && PdfRun.Italic(text) == new PdfRun(text) { Format = new() { Italic = true } }
                && PdfRun.Struck(text) == new PdfRun(text) { Format = new() { Strikeout = true } }
                && PdfRun.Underlined(text) == new PdfRun(text) { Format = new() { Underline = true } }
                && PdfRun.Superscript(text) == new PdfRun(text) { Format = new() { Script = PdfScript.Superscript } }
                && PdfRun.Subscript(text) == new PdfRun(text) { Format = new() { Script = PdfScript.Subscript } }
                && PdfRun.SmallCapitals(text) == new PdfRun(text) { Format = new() { SmallCaps = true } };
        });
}
