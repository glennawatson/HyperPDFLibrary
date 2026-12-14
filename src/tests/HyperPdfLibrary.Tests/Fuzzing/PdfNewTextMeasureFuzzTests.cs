// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks directional ties and measures each Unicode scalar once, whether the font is embedded or built in.</summary>
public sealed class PdfNewTextMeasureFuzzTests
{
    /// <summary>The first length above the stack buffer.</summary>
    private const int LongWord = 257;

    /// <summary>Weak and neutral characters do not vote. Equal numbers of strong characters use the first one's direction.</summary>
    [Test]
    public void DirectionFollowsTheStrongCharacters() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (count, right) =>
        {
            var text = string.Concat(Enumerable.Repeat(right ? "שa" : "aش", count + 1));
            return PdfNewTextMeasure.ReadsRightToLeft($"0 {text}") == right && PdfNewTextMeasure.ReadsRightToLeft($"{text}ب")
                && !PdfNewTextMeasure.ReadsRightToLeft($"{text}A") && !PdfNewTextMeasure.ReadsRightToLeft("12 .");
        });

    /// <summary>A missing supplementary character is one wide glyph; a measured word uses the embedded font only with a shaping buffer.</summary>
    [Test]
    public void WidthCountsScalarsRatherThanCodeUnits() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (extra, longWord) =>
        {
            var count = longWord ? LongWord + extra : 1;
            const float size = 10;
            const float missingWidth = 9;
            var word = new string('a', count);
            var fixture = new ShapingFixture();
            _ = fixture.Add('a');
            var source = PdfFontSource.OpenOrThrow(fixture.Build());
            var meter = new PdfNewTextMeasure.WordMeter(AppearanceFont.Courier, source, size, []);
            var shaped = PdfNewTextMeasure.Advance(meter, word);
            var builtin = size * AppearanceFontMetrics.MeasureAdvance(meter.Font, [(byte)'a'], 1) * count;
            var fallback = PdfNewTextMeasure.Advance(meter with { Glyphs = null }, $"{word}😀");
            const float tolerance = 0.01F;
            return Math.Abs(shaped - (PdfNewTextMeasure.Advance(meter, "a") * count)) < tolerance
                && Math.Abs(fallback - (builtin + missingWidth)) < tolerance && Math.Abs(PdfNewTextMeasure.Advance(meter with { Source = null }, "😀") - missingWidth) < tolerance;
        });
}
