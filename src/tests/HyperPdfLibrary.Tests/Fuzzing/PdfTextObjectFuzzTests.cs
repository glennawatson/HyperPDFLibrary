// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph selection, including large page coordinates and a glyph whose code maps to several characters.</summary>
public sealed class PdfTextObjectFuzzTests
{
    /// <summary>Characters in the fi ligature.</summary>
    private const int LigatureLength = 2;

    /// <summary>The ratio between the full glyph width and the selection's width.</summary>
    private const int Quarter = 4;

    /// <summary>The centre of a wide glyph controls selection even when both areas exceed the single-precision range.</summary>
    [Test]
    public void OnlyTheSelectedGlyphIsRemoved() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, alongX) =>
        {
            var text = new PdfTextObject { Text = "fix", CodeBytes = [offset, 0xFF] };
            var box = new PdfRectangle(0, 0, float.MaxValue, float.MaxValue);
            const float edge = float.MaxValue / Quarter;
            var sliver = alongX ? box with { Right = edge } : box with { Top = edge };
            text.SetGlyphs([new(offset, 0, 1, 0, LigatureLength, 0, 1, default, box), new(0xFF, 1, 1, LigatureLength, 1, 0, 1, default, new(-1, -1, -1, -1))]);
            if (text.Kind != PdfPageObjectKind.Text || text.IsVertical || text.RemoveGlyphsIn(sliver) != 0 || text.GetRemainingText() != "fix"
                || !text.GetGlyphText(0).SequenceEqual("fi") || !text.GetCodeBytes(0).SequenceEqual([offset]))
            {
                return false;
            }

            return text.RemoveGlyphsIn(box) == 1 && text.RemoveGlyphsIn(box) == 0 && !text.RemoveGlyph(0)
                && text.IsGlyphRemoved(0) && !text.IsGlyphRemoved(1) && text.IsModified && text.GetRemainingText() == "x"
                && text.RemoveGlyph(1) && text.RemovedCount == text.GlyphCount && text.GetRemainingText().Length == 0;
        });

    /// <summary>A zero-area selection can contain a point-glyph near either limit of the coordinate range.</summary>
    [Test]
    public void LargePointGlyphRetainsItsCentre() =>
        Gen.Bool.Sample(static negative =>
        {
            var point = negative ? float.MinValue : float.MaxValue;
            var box = new PdfRectangle(point, point, point, point);
            return PageGeometry.Covers(box, box) && !PageGeometry.Covers(default, box);
        });
}
