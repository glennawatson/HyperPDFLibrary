// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Render.Skia.Fonts;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks native glyph lookup and metric conventions using the bundled sans face.</summary>
public sealed class SkiaFontFaceFuzzTests
{
    /// <summary>The regular and bold weights used for the synthetic style request.</summary>
    private const int Regular = 400;

    /// <summary>The weight of a bold request.</summary>
    private const int Bold = 700;

    /// <summary>The font size for one thousand glyph units per em.</summary>
    private const float GlyphUnits = 1000F;

    /// <summary>Disposal is idempotent and no glyph operation may reuse the released face.</summary>
    [Test]
    public void DisposedFaceCannotLookupGlyphs()
    {
        using var data = SKData.CreateCopy(BundledFaces.Decode(BundledFamily.Sans, false, false)!);
        Gen.Int['A', 'Z'].Sample(letter =>
        {
            var face = new SkiaFontFace(SKTypeface.FromData(data), Regular, false);
            face.Dispose();
            face.Dispose();
            try
            {
                _ = face.GetGlyph(letter);
                return false;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        });
    }

    /// <summary>Checks random letters against the underlying font and exercises both native and synthetic styles.</summary>
    /// <param name="bold">Whether the native face is bold.</param>
    /// <param name="italic">Whether the native face is italic.</param>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public void BundledFaceReturnsNativeMetrics(bool bold, bool italic)
    {
        using var data = SKData.CreateCopy(BundledFaces.Decode(BundledFamily.Sans, bold, italic)!);
        Gen.Select(Gen.Int['A', 'Z'], Gen.Bool, Gen.Bool).Sample((letter, wantBold, wantItalic) =>
        {
            var typeface = SKTypeface.FromData(data);
            using var face = new SkiaFontFace(typeface, wantBold ? Bold : Regular, wantItalic);
            using var native = new SKFont(typeface, GlyphUnits);
            var glyph = face.GetGlyph(letter);
            var space = face.BuildOutline(face.GetGlyph(' '));
            return glyph == native.GetGlyph(letter) && glyph > 0 && face.GetAdvance(glyph) > 0
                && face.BuildOutline(glyph) is { IsEmpty: false } && (space is null || space.IsEmpty)
                && face.FamilyName == typeface.FamilyName && face.Weight == typeface.FontWeight && face.Italic == italic
                && face.Ascent > 0 && face.Descent <= 0 && face.GlyphCount == typeface.GlyphCount;
        });
    }

    /// <summary>Table tags have four letters, and out-of-range glyph indices have neither advances nor contours.</summary>
    [Test]
    public void TablesAndGlyphBoundsAreIndependentOfStyle()
    {
        using var data = SKData.CreateCopy(BundledFaces.Decode(BundledFamily.Sans, false, false)!);
        Gen.Int[1, ushort.MaxValue].Sample(offset =>
        {
            using var face = new SkiaFontFace(SKTypeface.FromData(data), Regular, false);
            var pastEnd = face.GlyphCount + offset - 1;
            return face.GetGlyph(-offset) == 0 && face.GetAdvance(-offset) == 0 && face.GetAdvance(pastEnd) == 0
                && face.BuildOutline(-offset) is null && face.BuildOutline(pastEnd) is null
                && !face.GetTable("head").IsEmpty && face.GetTable("XXXX").IsEmpty && face.GetTable(string.Empty).IsEmpty;
        });
    }
}
