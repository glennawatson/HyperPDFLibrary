// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks decoration classification independently of where the glyph sits on the page.</summary>
public sealed class TextDecorationScanFuzzTests
{
    /// <summary>The height and width of the test cell.</summary>
    private const int Cell = 20;

    /// <summary>The colour of paper in the text device.</summary>
    private const uint White = 0xFFFFFF;

    /// <summary>Translation preserves underlines, strikes and highlights, including combined decorations.</summary>
    [Test]
    public void MarksFollowTheGlyph() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (x, y) =>
    {
        var cell = new PdfRectangle(x, y, x + Cell, y + Cell);
        var glyph = default(PdfTextChar) with { Origin = new(x, y), LooseBox = cell };
        var style = new TextStyleTable([TextRunStyle.None], [0], null);
        var underline = new TextMark(cell with { Bottom = y - 1, Top = y }, 0);
        const int StrikeOffset = 5;
        var strike = new TextMark(cell with { Bottom = y + StrikeOffset, Top = y + StrikeOffset + 1 }, 0);
        var highlight = new TextMark(cell, 1);
        const PdfTextDecorations Wanted = PdfTextDecorations.Highlight | PdfTextDecorations.Underline | PdfTextDecorations.Strikeout;
        var found = TextDecorationScan.Detect([glyph, glyph], style with { RunOfChar = [0, -1] }, [strike, highlight, underline]);
        if (found is null || found[0] != Wanted || found[1] != Wanted)
        {
            return false;
        }

        var rotated = TextRunStyle.None with { Matrix = Matrix3x2.CreateRotation(1) };
        var thin = cell with { Top = y };
        var narrow = cell with { Right = x };
        return TextDecorationScan.Detect([glyph], style with { Styles = [rotated] }, [highlight]) is null
            && TextDecorationScan.Detect(
                [glyph with { LooseBox = thin }, glyph with { LooseBox = narrow }, glyph with { Kind = PdfTextCharKind.Generated }],
                style with { RunOfChar = [0, 0, 0] },
                [highlight]) is null;
    });

    /// <summary>Lines and boxes too far away, too tall, too short or the same colour as the text or paper are ignored.</summary>
    [Test]
    public void UnrelatedPaintDoesNotDecorate() => Gen.Byte.Sample(static offset =>
    {
        var cell = new PdfRectangle(0, offset, Cell, offset + Cell);
        var glyph = default(PdfTextChar) with { LooseBox = cell, Origin = new(0, offset) };
        var styles = new TextStyleTable([TextRunStyle.None], [0], null);
        const int Far = 400;
        const int Short = 5;
        const int AboveBaseline = 4;
        const int BelowBaseline = -10;
        const int Tall = 60;
        var marks = new List<TextMark>
        {
            new(cell, White),
            new(cell, 0),
            new(cell with { Left = Cell }, 1),
            new(cell with { Bottom = offset - Far, Top = offset - Far + 1 }, 1),
            new(cell with { Bottom = offset + Far, Top = offset + Far + 1 }, 1),
            new(cell with { Top = offset + Short }, 1),
            new(cell with { Top = offset + Tall }, 1),
            new(cell with { Bottom = offset + AboveBaseline }, 1),
            new(cell with { Bottom = offset + BelowBaseline, Top = offset + 1 }, 1),
            new(cell with { Bottom = offset + BelowBaseline - Short, Top = offset + BelowBaseline - Short + 1 }, 1),
            new(cell with { Bottom = offset + 1, Top = offset + 1 + 1 }, 1),
            new(cell with { Bottom = offset - BelowBaseline, Top = offset - BelowBaseline + 1 }, 1),
        };
        return TextDecorationScan.Detect([glyph], styles, marks) is null;
    });
}
