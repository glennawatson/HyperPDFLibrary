// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks list detection from positioned text rather than relying on a document's fonts.</summary>
public sealed class LayoutListLabelsFuzzTests
{
    /// <summary>The maximum accepted decimal label.</summary>
    private const int MaxNumber = 999;

    /// <summary>The space between a label and its text, in points.</summary>
    private const int Gap = 8;

    /// <summary>Short decimal words with a closing mark keep their value; removing the gap leaves a single word, not a list.</summary>
    [Test]
    public void NumbersNeedADelimiterAndAWordBreak() =>
        Gen.Select(Gen.Int[0, MaxNumber + 1], Gen.Bool, Gen.Bool).Sample(
            static (number, bracket, gap) =>
            {
                var token = number.ToString(CultureInfo.InvariantCulture);
                var wrapped = bracket ? $"({token})" : $"{token}.";
                var label = Measure(wrapped, gap);
                return label.Exists == (number <= MaxNumber && gap) && (!label.Exists || (label.Kind == PdfListNumbering.Decimal && label.Number == number))
                    && !Measure(token, gap).Exists;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Mixed shapes, malformed words and out-of-order numbers cannot supply the next number in a counted list.</summary>
    [Test]
    public void OnlyConsecutiveLabelsFormNumberedRuns() =>
        Gen.Bool.Sample(
            static upper =>
            {
                var one = Measure(upper ? "I)" : "i)", true);
                var two = Measure(upper ? "II)" : "ii)", true);
                var three = Measure(upper ? "III)" : "iii)", true);
                var four = Measure(upper ? "IV)" : "iv)", true);
                var roman = upper ? PdfListNumbering.UpperRoman : PdfListNumbering.LowerRoman;
                var alpha = upper ? PdfListNumbering.UpperAlpha : PdfListNumbering.LowerAlpha;
                var first = Measure(upper ? "A." : "a.", true);
                var next = Measure(upper ? "B." : "b.", true);
                return LayoutListLabels.Resolve([one, two, three, four]) == roman && LayoutListLabels.Resolve([first, next]) == alpha
                    && LayoutListLabels.Resolve([one, three]) is null && LayoutListLabels.Resolve([first, Measure("1.", true)]) is null
                    && LayoutListLabels.Resolve([Measure("0)", true)]) is null && LayoutListLabels.Resolve([]) is null;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>The shape of a bullet comes from its glyph; private-use symbols are treated as filled bullets.</summary>
    /// <param name="symbols">Glyphs denoting this shape.</param>
    /// <param name="shape">The expected numbering.</param>
    [Test]
    [Arguments("•●·*\uE000\uF8FF", PdfListNumbering.Disc)]
    [Arguments("○◦∘", PdfListNumbering.Circle)]
    [Arguments("▪■□⬛", PdfListNumbering.Square)]
    [Arguments("-−", PdfListNumbering.None)]
    public void BulletsHaveShapesNotNumbers(string symbols, PdfListNumbering shape) =>
        Gen.Byte.Sample(
            index =>
            {
                var bullet = Measure(symbols[index % symbols.Length].ToString(), true);
                return bullet.IsBullet && bullet.Kind == shape && LayoutListLabels.Resolve([bullet, bullet]) == shape
                    && LayoutListLabels.Resolve([bullet, Measure("1.", true)]) is null;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Unknown words, long words and non-text lines are not labels.</summary>
    [Test]
    public void NonLabelsDoNotConsumeAnyItems() =>
        Gen.OneOf(string.Empty, "?", "(", "az.", "Ix)", "a1.", "0000.", "abcdefgh.", "\uFFFF", "é.", "(X]", "aa", "Ω", "1. ").Sample(
            static token =>
            {
                LayoutItem[] empty = [new(default, 0, 0, 0)];
                return !Measure(token, true).Exists && !LayoutListLabels.Measure(token, empty, new(0, 1, default)).Exists
                    && !LayoutListLabels.Measure(token, empty, new(0, 1, default, LayoutLineKind.Image, 0)).Exists;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Measures one word followed by a second word, with an optional gap.</summary>
    /// <param name="word">The candidate word.</param>
    /// <param name="gap">Whether the words are separated.</param>
    /// <returns>The inferred label.</returns>
    private static ListLabel Measure(string word, bool gap)
    {
        var next = word.Length + (gap ? Gap : 0);
        LayoutItem[] items = [new(new(0, 0, word.Length, 1), 0, 0, word.Length), new(new(next, 0, next + 1, 1), 1, word.Length, 1)];
        return LayoutListLabels.Measure($"{word}x", items, new(0, items.Length, new(0, 0, next + 1, 1)));
    }
}
