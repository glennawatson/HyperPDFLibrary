// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;
using HyperPdfLibrary.Writing;
using Alignment = HyperPdfLibrary.PageObjects.PdfPageContentTextReplacement.LineAlignment;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks whole-paragraph edits and the placement of lines with different alignment and writing directions.</summary>
public sealed class PdfPageContentTextReplacementFuzzTests
{
    /// <summary>The number of generated paragraphs.</summary>
    private const int Samples = 32;

    /// <summary>Long paragraphs cannot store row positions on the stack.</summary>
    private const int LongRows = 33;

    /// <summary>A single row supplies its own baseline. Word spacing extends a standard-font justified line to its target width.</summary>
    [Test]
    public void StandardFontJustificationUsesWordSpacing() =>
        Gen.Byte.Sample(static offset =>
        {
            const float width = 3.5F;
            var glyph = new PdfTextObject();
            glyph.SetGlyphs([new(0, 0, 1, 0, 1, 0, 1, new(0, offset), default)]);
            var shape = PdfPageContentTextReplacement.ShapeOf([glyph], Vector2.UnitX, 1, false);
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(string.Empty), null);
            var page = PdfPageContentReader.Read(doc, 0);
            var lines = shape with { Alignment = Alignment.Justified, First = new(0, width), Next = new(0, width) };
            PdfPageContentTextReplacement.WriteLines(page, "ab ab ab ab ab", lines, new(AppearanceFont.Courier, null, 1, PdfPaint.Black));
            return shape.Leading > 1 && Math.Abs(shape.Baseline - offset) < float.Epsilon && CollectionsMarshal.AsSpan(page.Appended).IndexOf(" Tw"u8) >= 0;
        });

    /// <summary>The longest run in a row supplies its baseline. Tiny superscripts do not move the next row, even under a large text matrix.</summary>
    [Test]
    public void RowBaselineComesFromTheLongestRun() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, rtl) =>
        {
            const float raised = 0.5F;
            const int leading = 5;
            const float scale = 1e30F;
            var mark = new PdfTextObject();
            var words = new PdfTextObject { TextMatrix = Matrix3x2.CreateScale(scale) };
            var next = new PdfTextObject();
            var glyph = new PdfTextGlyph(0, 0, 1, 0, 1, 0, 1, new(0, offset), default);
            mark.SetGlyphs([glyph with { Origin = new(0, offset + raised) }]);
            words.SetGlyphs([glyph, glyph with { Origin = new(1, offset) }]);
            next.SetGlyphs([glyph with { Origin = new(0, offset - leading) }]);
            var shape = PdfPageContentTextReplacement.ShapeOf([mark, words, mark, next], Vector2.UnitX, 1, rtl);
            return Math.Abs(shape.Leading - leading) < float.Epsilon && Math.Abs(shape.Baseline - offset) < float.Epsilon && Math.Abs(shape.First.Width - scale) < float.Epsilon;
        });

    /// <summary>An empty paragraph cannot supply a direction, while a zero-width line aligns to the right without stretching.</summary>
    /// <returns>The generated placement assertions.</returns>
    [Test]
    public Task ZeroWidthLinesAndEmptyParagraphs() =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(static async (offset, empty) =>
        {
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(string.Empty), null);
            var page = PdfPageContentReader.Read(doc, 0);
            PdfTextObject[] lines = empty ? [] : [new PdfTextObject()];
            await Assert.That(() => PdfPageContentTextReplacement.ReplaceParagraph(page, lines, "replacement", AppearanceFont.Helvetica, 1, null)).Throws<ArgumentException>();
            var place = PdfPageContentTextReplacement.PlaceRightToLeft(new(offset, 1), new(Vector2.Zero, Vector2.UnitX, 0, 0), 0);
            await Assert.That(place.Origin).IsEqualTo(new(offset + 1, 0));
            await Assert.That(place.Stretch).IsEqualTo(1F);
        });

    /// <summary>Justification and font changes keep the non-space glyphs of the paragraph, including when several lines share a font subset.</summary>
    [Test]
    public void EmbeddedParagraphUsesCompleteFontSubsets() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (rtl, spaced, extra) =>
            {
                const int lineWidth = 6;
                const int wordsPerRun = 12;
                var words = string.Join(' ', Enumerable.Repeat(spaced ? "Ω" : "ΩΩΩΩΩ", wordsPerRun));
                var bytes = PageObjectSamples.Edit(PageObjectSamples.Page(string.Empty), content =>
                {
                    var shape = new PdfPageContentTextReplacement.ParagraphShape(Vector2.UnitX, Alignment.Justified, rtl, 1, extra, new(0, lineWidth), new(1, lineWidth));
                    var style = new PdfPageContentTextReplacement.LineStyle(AppearanceFont.Helvetica, PdfBundledFonts.OpenOrThrow(PdfBundledFontFamily.Emoji, false, false), 1, PdfPaint.Black);
                    PdfPageContentTextReplacement.WriteLines(content, $"{words}\n😀\nΩ", shape, style);
                });
                using var doc = PdfDocumentReader.Open(bytes, null);
                var text = string.Concat(PdfPageContentReader.Read(doc, 0).Objects.OfType<PdfTextObject>().Select(static item => item.Text));
                return text.Replace(" ", string.Empty, StringComparison.Ordinal) == $"{words.Replace(" ", string.Empty, StringComparison.Ordinal)}😀Ω";
            },
            iter: Samples);

    /// <summary>Right, left, centred and justified outlines retain the same alignment after translation.</summary>
    [Test]
    public void AlignmentTracksTheEdgesNotThePageOrigin() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, rtl) =>
        {
            const int step = 8;
            const int width = 64;
            var left = (float)offset;
            var right = left + width;
            var preferred = rtl ? Alignment.Right : Alignment.Left;
            return PdfPageContentTextReplacement.DetectAlignment([left], [right], 1, rtl) == preferred
                && PdfPageContentTextReplacement.DetectAlignment([left, left], [right, right], 1, rtl) == preferred
                && PdfPageContentTextReplacement.DetectAlignment([left, left + step], [right, right - step], 1, rtl) == Alignment.Centre
                && PdfPageContentTextReplacement.DetectAlignment([left, left + step], [right, right + step], 1, rtl) == preferred
                && PdfPageContentTextReplacement.DetectAlignment([left, left], [right, right - step], 1, rtl) == Alignment.Left
                && PdfPageContentTextReplacement.DetectAlignment([left, left + step], [right, right], 1, rtl) == Alignment.Right
                && PdfPageContentTextReplacement.DetectAlignment([left, left, left + step], [right, right, right], 1, rtl) == (rtl ? Alignment.Justified : Alignment.Right)
                && PdfPageContentTextReplacement.DetectAlignment([left, left, left], [right, right, right - step], 1, rtl) == (rtl ? Alignment.Left : Alignment.Justified)
                && !PdfPageContentTextReplacement.IsJustified([left, left, left + step], [right, right, right - step], 1, true)
                && !PdfPageContentTextReplacement.IsJustified([left, left + step, left], [right, right + step, right], 1, true)
                && !PdfPageContentTextReplacement.IsJustified([left, left + step, left], [right, right + step, right], 1, false)
                && !PdfPageContentTextReplacement.IsJustified([left, left, left + step], [right, right, right - step], 1, false);
        });

    /// <summary>Two lines with the same centre do not overflow when their absolute positions are much larger than their widths.</summary>
    [Test]
    public void LargeCentredLinesKeepTheirSpan() =>
        Gen.Bool.Sample(static rtl =>
        {
            const int exponent = 125;
            const float lower = 5;
            const float upper = 7;
            const float ratio = 0.5F;
            var unit = MathF.ScaleB(1, exponent);
            var left = lower * unit;
            var right = upper * unit;
            float[] starts = [left, left + (unit * ratio)];
            float[] ends = [right, right - (unit * ratio)];
            var aligned = PdfPageContentTextReplacement.DetectAlignment(starts, ends, 1, rtl);
            var span = PdfPageContentTextReplacement.SpanOf(aligned, starts, ends, 0, 1);
            var other = PdfPageContentTextReplacement.SpanOf(Alignment.Right, starts, ends, 1, 1);
            return aligned == Alignment.Centre && span == new PdfPageContentTextReplacement.LineSpan(left, right - left) && other == span;
        });

    /// <summary>Invalid device component counts and non-device colours use black. Valid CMYK colours retain all four channels.</summary>
    [Test]
    public void ReplacementFillUsesDeviceOperandsOnly() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (invalid, device) =>
        {
            var builder = default(PdfContentBuilder);
            try
            {
                var paint = new PdfPaint(device ? KnownName.DeviceCMYK : KnownName.Pattern, invalid ? [] : [0, 1, 0, 1], default);
                PdfPageContentTextReplacement.SetFill(ref builder, paint);
                return builder.WrittenSpan.SequenceEqual(device && !invalid ? "0 1 0 1 k\n"u8 : "0 g\n"u8);
            }
            finally
            {
                builder.Dispose();
            }
        });

    /// <summary>The original paragraph is removed and every replacement word appears once after saving and reopening.</summary>
    [Test]
    public void WrappedWordsSurviveRegeneration() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (longParagraph, empty, suffix) =>
            {
                var old = $"BT /F1 10 Tf 12 TL 5 100 Td (original) Tj {string.Concat(Enumerable.Repeat("T* (text) Tj ", longParagraph ? LongRows : 1))}ET";
                var word = new string('x', 1 + suffix);
                var replacement = empty ? string.Empty : $"  first {word}\r\n\nlast ";
                var bytes = PageObjectSamples.Edit(PageObjectSamples.Page(old), content =>
                {
                    var lines = content.Objects.OfType<PdfTextObject>().Reverse().Prepend(new()).ToArray();
                    PdfPageContentTextReplacement.ReplaceParagraph(content, lines, replacement, AppearanceFont.Courier, longParagraph ? 1 : 0, null);
                });
                using var doc = PdfDocumentReader.Open(bytes, null);
                var text = string.Concat(PdfPageContentReader.Read(doc, 0).Objects.OfType<PdfTextObject>().Select(static line => line.Text));
                return text.Replace(" ", string.Empty, StringComparison.Ordinal) == (empty ? string.Empty : $"first{word}last");
            },
            iter: Samples);

    /// <summary>Single-object replacements retain the baseline and remove only the old glyphs, including when only deleting.</summary>
    [Test]
    public void ReplacingAShowLeavesItsNeighboursAlone() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (bare, empty, rgb) =>
        {
            var bytes = PageObjectSamples.Edit(PageObjectSamples.Page($"{(rgb ? "1 0 0 rg" : "0 1 0 0 k")} BT /F1 10 Tf 5 100 Td (one) Tj (two) Tj ET"), content =>
            {
                var first = (PdfTextObject)content.Objects[0];
                var replacement = empty ? string.Empty : "new";
                PdfPageContentTextReplacement.Replace(content, new(), replacement);
                if (bare)
                {
                    PdfPageContentTextReplacement.Replace(content, first, replacement);
                }
                else
                {
                    PdfPageContentTextReplacement.Replace(content, first, replacement, AppearanceFont.Helvetica, 1, null);
                }
            });
            using var doc = PdfDocumentReader.Open(bytes, null);
            var words = PdfPageContentReader.Read(doc, 0).Objects.OfType<PdfTextObject>().Select(static text => text.Text).ToList();
            return words.Contains("two") && !words.Contains("one") && words.Contains("new") == !empty;
        });

    /// <summary>Line direction stays normalized for extreme, tiny and degenerate text matrices.</summary>
    [Test]
    public void DirectionAndSizeDoNotOverflowIntermediateSquares() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (tiny, zero, negative) =>
        {
            var nonzero = tiny ? float.Epsilon : float.MaxValue;
            var scale = zero ? 0 : nonzero;
            var sign = negative ? -1 : 1;
            var text = new PdfTextObject { FontSize = 1, TextMatrix = new(scale * sign, 0, 0, scale, 0, 0) };
            return PdfPageContentTextReplacement.GetDirection(text) == (zero ? Vector2.UnitX : Vector2.UnitX * sign)
                && Math.Abs(PdfPageContentTextReplacement.GetSize(text) - (zero ? 1 : scale)) < float.Epsilon;
        });

    /// <summary>A final line aligns to its own span. A non-final justified line widens gaps without moving the baseline.</summary>
    [Test]
    public void AlignmentPlacesTheLineInsideItsOwnSpan() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Byte)).Sample(static (rtl, final, embedded, spaced, index) =>
        {
            const int firstWidth = 32;
            const int laterWidth = 16;
            const int half = 2;
            var number = (index & 1) == 0 ? 0 : 1;
            var line = new PdfPageContentTextReplacement.WrappedLine(spaced ? "a b" : "ab", final);
            var width = (index & half) == 0 ? 1 : laterWidth;
            var span = new PdfPageContentTextReplacement.LineSpan(number, number == 0 ? firstWidth : laterWidth);
            foreach (var alignment in Enum.GetValues<PdfPageContentTextReplacement.LineAlignment>())
            {
                var shape = new PdfPageContentTextReplacement.ParagraphShape(Vector2.UnitX, alignment, rtl, 1, 0, new(0, firstWidth), new(1, laterWidth));
                var placed = PdfPageContentTextReplacement.Place(shape, line, number, width, embedded);
                if (placed.Direction != Vector2.UnitX || Math.Abs(placed.Origin.Y + number) >= float.Epsilon || placed.WordSpacing < 0 || placed.CharacterSpacing < 0)
                {
                    return false;
                }

                if (placed.Origin.X < span.Start || placed.Origin.X + width > span.Start + span.Width || (rtl && placed.CharacterSpacing != 0))
                {
                    return false;
                }
            }

            return true;
        });
}
