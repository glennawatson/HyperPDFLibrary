// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks replacement sequences and word gaps using positioned glyphs without a document interpreter.</summary>
public sealed class TextLineAssemblyFuzzTests
{
    /// <summary>A gap larger than the width of the test font's space.</summary>
    private const int WideGap = 3;

    /// <summary>A marked sequence repeated across runs contributes its replacement once in either writing direction.</summary>
    [Test]
    public void ReplacementCrossesRunBoundaries() => Gen.Select(Gen.OneOf(string.Empty, "a", "abc"), Gen.Bool, Gen.Byte).Sample(static (replacement, vertical, offset) =>
    {
        var state = new TextPageBuildState();
        var font = new TextTestFont(new(null), vertical, false);
        var matrix = Matrix3x2.CreateTranslation(offset, offset);
        var mark = new TextMarks(1, replacement);
        var run = new TextRun(font, 1, 0, matrix, 0, 1 + 1, mark, 0, 0);
        state.Runs.Add(run);
        state.Runs.Add(run with { FirstGlyph = run.GlyphCount, GlyphCount = 1, Matrix = Matrix3x2.CreateTranslation(offset + WideGap, offset) });
        state.Glyphs.Add(Glyph('x', 0));
        state.Glyphs.Add(Glyph('y', 1));
        state.Glyphs.Add(Glyph('z', WideGap));
        var page = TextPageBuild.Build(state, new(0, default, new(null), default), false);
        return page.Text == replacement && page.Chars.ToArray().All(static character => character.Kind == PdfTextCharKind.ActualText && character.Code == -1);
    });

    /// <summary>Gaps generate one separating space but never insert an extra space by an explicit space or between CJK glyphs.</summary>
    [Test]
    public void WordGapsFollowTheNeighboringGlyphs() => Gen.Select(Gen.OneOf('a', ' ', '木'), Gen.OneOf('b', ' ', '林'), Gen.Byte).Sample(static (left, right, offset) =>
    {
        var state = new TextPageBuildState();
        var font = new TextTestFont(new(null), false, false);
        var run = new TextRun(font, 1, 0, Matrix3x2.CreateTranslation(offset, 0), 0, 1 + 1, TextMarks.None, 0, 0);
        state.Runs.Add(run);
        state.Glyphs.Add(Glyph(left, 0));
        state.Glyphs.Add(Glyph(right, WideGap));
        var page = TextPageBuild.Build(state, new(0, default, new(null), default), false);
        var space = left != ' ' && right != ' ' && !(left == '木' && right == '林');
        var expected = left == ' ' && right == ' ' ? " " : $"{left}{(space ? " " : string.Empty)}{right}";
        return page.Text == expected;
    });

    /// <summary>Reversed drawing order is sorted on a shared baseline. Changing direction or writing mode starts a new line.</summary>
    [Test]
    public void FramesDecideLineMembership() => Gen.Byte.Sample(static offset =>
    {
        var horizontal = new TextTestFont(new(null), false, false);
        var vertical = new TextTestFont(new(null), true, false);
        var right = new TextRun(horizontal, 1, 0, Matrix3x2.CreateTranslation(offset + WideGap, 0), 0, 1, TextMarks.None, 0, 0);
        var left = right with { FirstGlyph = 1, Matrix = Matrix3x2.CreateTranslation(offset, 0) };
        foreach (var next in new[] { left, left with { Font = vertical }, left with { FontSize = -1 }, left with { Matrix = left.Matrix with { M12 = 1 } } })
        {
            var state = new TextPageBuildState();
            state.Runs.Add(right);
            state.Runs.Add(next);
            state.Glyphs.Add(Glyph('r', 0));
            state.Glyphs.Add(Glyph('l', 0));
            var result = TextPageBuild.Build(state, new(0, default, new(null), default), false);
            if (result.Text != (next == left ? "l r" : "r\r\nl"))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>A small adjustment above the universal minimum can still be smaller than half this font's space.</summary>
    [Test]
    public void KerningIsNotAWordGap() => Gen.Byte.Sample(static offset =>
    {
        const float Kerning = 0.11F;
        var state = new TextPageBuildState();
        var font = new TextTestFont(new(null), false, false);
        state.Runs.Add(new(font, 1, 0, Matrix3x2.Identity, 0, 1 + 1, TextMarks.None, 0, 0));
        state.Glyphs.Add(Glyph('a', offset));
        var second = Glyph('b', offset + 1);
        state.Glyphs.Add(second with { Pen = second.Pen + Kerning });
        var page = TextPageBuild.Build(state, new(0, default, new(null), default), false);
        state.Runs.Add(new(font, 1, 0, Matrix3x2.Identity, 0, 1 + 1, TextMarks.None, 0, 0));
        state.Glyphs.Add(Glyph('a', 0));
        state.Glyphs.Add(Glyph('b', WideGap) with { UnicodeLength = 0 });
        var blank = TextPageBuild.Build(state, page.Page, false);
        return page.Text == "ab" && blank.GetChar(blank.CharCount - 1).Kind == PdfTextCharKind.NotUnicode;
    });

    /// <summary>Makes one glyph with a unit cell and advance.</summary>
    /// <param name="value">The mapped character.</param>
    /// <param name="position">The pen position.</param>
    /// <returns>The glyph relative to its run.</returns>
    private static TextGlyph Glyph(char value, int position)
    {
        var box = new PdfRectangle(position, 0, position + 1, 1);
        return new(value, value, 1, position, 1, new(position, 0), box, box);
    }
}
