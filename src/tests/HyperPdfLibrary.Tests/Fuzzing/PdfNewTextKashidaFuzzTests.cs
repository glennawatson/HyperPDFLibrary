// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.TestAssets.Shaping;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Arabic justification against glyph advances in a small font with known widths.</summary>
public sealed class PdfNewTextKashidaFuzzTests
{
    /// <summary>The maximum tatweels inserted at a joining position.</summary>
    private const int Maximum = 4;

    /// <summary>The number of generated fonts.</summary>
    private const int Samples = 32;

    /// <summary>Insertion respects marks, line boundaries and the maximum stretch even for targets outside the integer range.</summary>
    [Test]
    public void StretchesOnlyWhereLettersJoin() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (includeTatweel, zeroAdvance, extra) =>
            {
                var fixture = new ShapingFixture();
                fixture.AddAll("با");
                if (includeTatweel)
                {
                    _ = fixture.AddMapped('t', 'ـ', zeroAdvance ? 0 : ShapingFixture.Advance);
                }

                var meter = new PdfNewTextMeasure.WordMeter(default, PdfFontSource.OpenOrThrow(fixture.Build()), 1, []);
                const string text = "بَاب";
                var result = PdfNewTextKashida.Stretch(text, float.MaxValue, meter);
                var expected = includeTatweel && !zeroAdvance ? $"بَ{new string('ـ', Maximum)}اب" : text;
                const string pair = "بب A";
                var doubled = PdfNewTextKashida.Stretch(pair, float.MaxValue, meter);
                return result == expected && PdfNewTextKashida.Stretch(text, float.NaN, meter) == text && PdfNewTextKashida.Stretch(text, -extra, meter) == text
                    && doubled == (includeTatweel && !zeroAdvance ? $"ب{new string('ـ', Maximum)}ب A" : pair)
                    && PdfNewTextKashida.Stretch("اب", extra, meter) == "اب" && PdfNewTextKashida.Stretch(text, extra, meter with { Source = null }) == text;
            },
            iter: Samples);

    /// <summary>A wider contextual glyph can use up several strokes' allowance; correction may leave no room for any.</summary>
    [Test]
    public void ContextualWidthsDetermineTheFinalCount() =>
        Gen.Bool.Sample(static narrow =>
        {
            const int ligature = 4;
            var fixture = new ShapingFixture();
            fixture.AddAll("باـ");
            var wide = fixture.AddMapped('w', 0, ShapingFixture.Advance * Maximum);
            var lookup = fixture.Gsub.AddLookup(ligature, 0, GsubSubtables.Ligature(fixture.Id('ب'), new LigatureRule(wide, [fixture.Id('ـ')])));
            fixture.UseGsub("liga", lookup);
            var meter = new PdfNewTextMeasure.WordMeter(default, PdfFontSource.OpenOrThrow(fixture.Build()), 1, []);
            const string text = "با";
            var width = PdfNewTextMeasure.Advance(meter, text);
            var stroke = PdfNewTextMeasure.Advance(meter, "ـ");
            var target = width + ((narrow ? 1 : Maximum) * stroke);
            var result = PdfNewTextKashida.Stretch(text, target, meter);
            return result.Replace("ـ", string.Empty, StringComparison.Ordinal) == text && PdfNewTextMeasure.Advance(meter, result) <= target;
        });
}
