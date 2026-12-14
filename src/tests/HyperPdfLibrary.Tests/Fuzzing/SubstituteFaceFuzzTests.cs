// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks substitute glyph selection, metrics, transformed outlines and vertical forms.</summary>
public sealed class SubstituteFaceFuzzTests
{
    /// <summary>System glyphs retain backend metrics and bounds and try the symbolic private-use page for a missing byte.</summary>
    [Test]
    public void SystemGlyphsAndOutlines() => Gen.Byte.Sample(static seed =>
    {
        var backend = new SystemFontMatcherFuzzTests.Face("System");
        using var face = new SubstituteFace(backend, true);
        var glyph = 1 + (seed % byte.MaxValue);
        var shift = Matrix3x2.CreateTranslation(seed, 1);
        return face.IsSubstitute && !face.IsBundled && face.IsRequestedFamily && face.GlyphCount == backend.GlyphCount
            && FuzzInputs.Near(face.Ascent, backend.Ascent) && FuzzInputs.Near(face.Descent, backend.Descent) && face.GetGlyph(-1) == 0 && face.GetGlyph(glyph) == glyph
            && FuzzInputs.Near(face.GetAdvance(glyph), glyph) && face.GetAdvance(-1) == 0 && face.GetNamedGlyph("A"u8) == 0
            && face.GetSymbolGlyph(-1) == 0 && face.GetSymbolGlyph(0) == 1 && face.GetSymbolGlyph(glyph) == glyph
            && face.BuildOutline(-1, shift) is null && face.BuildOutline(0, shift) is null
            && face.BuildOutline(glyph, Matrix3x2.Identity)?.Bounds == new PdfRect(0, 0, glyph, 1)
            && face.BuildOutline(glyph, shift)?.Bounds == new PdfRect(seed, 1, glyph + seed, sizeof(ushort))
            && face.GetVerticalGlyph(0, seed) == 0 && face.GetVerticalGlyph(glyph, seed) == glyph && face.GetVerticalGlyph(glyph, seed) == glyph;
    });

    /// <summary>A vertical GSUB feature changes only the covered glyph, while a bundled face retains the glyph it selects.</summary>
    [Test]
    public void VerticalAndBundledGlyphs() => Gen.Byte.Sample(
        static seed =>
        {
            const int horizontal = 10;
            const int vertical = 20;
            const int longVowel = 0x30FC;
            using var system = new SubstituteFace(new VerticalFormsTests.TableFace(VerticalFormsTests.SubstitutionWith("vert")), false);
            var resources = new PdfFontResources();
            using var bundled = BundledFaces.Get(resources, BundledFamily.Sans, false, false)!;
            var glyph = bundled.GetGlyph('A');
            return system.GetVerticalGlyph(horizontal, longVowel) == vertical && system.GetVerticalGlyph(horizontal + 1, longVowel) == horizontal + 1
                && bundled.IsBundled && !bundled.IsRequestedFamily && glyph > 0 && bundled.GetNamedGlyph("unknown-glyph"u8) == 0
                && bundled.GetAdvance(glyph) > 0 && bundled.GetVerticalGlyph(glyph, seed) == glyph && bundled.GetSymbolGlyph(seed) >= 0
                && bundled.BuildOutline(glyph, Matrix3x2.Identity) is { Commands.IsEmpty: false };
        },
        iter: sizeof(uint));
}
