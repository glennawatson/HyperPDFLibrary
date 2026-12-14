// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks grapheme boundaries and font selection across independently chosen clusters and fallback policies.</summary>
public sealed class FontFallbackResolverFuzzTests
{
    /// <summary>A cluster stays intact, including regional flags, variation selectors, marks and unfinished UTF-16.</summary>
    [Test]
    public void KeepsCompleteTextElements() =>
        Gen.Select(
            Gen.OneOf("a", "a\u0301", "a\u20dd", "a\u093e", "a\ufe0f", "字\U000e0100", "👩🏽‍💻", "🎉\U000e0067\U000e007f", "🇦🇺", "🇦", "\r\n", "a\u200c", "\ud800", "\udfff"),
            Gen.Bool).Sample(
            static (element, append) =>
            {
                var text = append ? $"{element}x" : element;
                var trailingJoiner = $"{text[^1]}\u200d";
                return FontFallbackResolver.GetNextClusterLength(text) == StringInfo.GetNextTextElementLength(text)
                    && FontFallbackResolver.GetNextClusterLength(trailingJoiner) == trailingJoiner.Length;
            });

    /// <summary>Resolved runs cover the original text in order and measure as the sum of the selected primary fonts.</summary>
    [Test]
    public void FallbackRunsCoverAndMeasureTheInput() =>
        Gen.Select(Gen.OneOf("A", "∑", "🎉", "B", "\u200d", "\ud800").Array, Gen.Bool, Gen.Bool).Sample(static (pieces, automatic, explicitFont) =>
        {
            var creator = new PdfDocumentCreator(new() { UseDefaultFallbackFonts = automatic });
            var primary = creator.AddBuiltInFont(AppearanceFont.Helvetica);
            var emoji = creator.EmbedBundledFont(PdfBundledFontFamily.Emoji, false, false);
            var withFallback = primary.WithFallbacks([emoji]);
            var font = FontFallbackResolver.ResolveScopedFont(explicitFont ? primary : null, null, withFallback);
            var text = string.Concat(pieces);
            var runs = new List<PdfFontFallbackRun> { new(0, 0, primary) };
            font.SplitRuns(text, runs);
            var offset = 0;
            var measured = 0F;
            foreach (var run in runs)
            {
                if (run.Start != offset || run.Length <= 0)
                {
                    return false;
                }

                measured += run.Font.MeasurePrimary(text.AsSpan(run.Start, run.Length), 1);
                offset += run.Length;
            }

            return offset == text.Length && MathF.Abs(measured - font.Measure(text, 1)) < float.Epsilon
                && runs.SequenceEqual(font.SplitRuns(text)) && ReferenceEquals(FontFallbackResolver.ApplyFallbacks(font, font.Fallbacks), font)
                && FontFallbackResolver.ResolveNextRun(font, [], out var emptyFont) == 0 && ReferenceEquals(emptyFont, font);
        });
}
