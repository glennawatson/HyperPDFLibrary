// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks metrics, names and outlines exposed by a managed font face.</summary>
public sealed class FontProgramFaceFuzzTests
{
    /// <summary>Program glyph IDs and scaled metrics agree with the face built on it.</summary>
    [Test]
    public void FamilyMetricsAndNumberedGlyphs() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, italic) =>
    {
        const float tolerance = 0.001F;
        const int normalWeight = 400;
        var program = CffProgramTests.Parse();
        var family = $"Family {seed}";
        var weight = normalWeight + seed;
        using var face = new FontProgramFace(family, weight, italic, program);
        var glyph = seed % program.GlyphCount;
        foreach (var prefix in new[] { "glyph", "index", "gid", "g", "cid" })
        {
            if (program.GetGlyphByName(Encoding.ASCII.GetBytes($"{prefix}{glyph}")) != glyph
                || program.GetGlyphByName(Encoding.ASCII.GetBytes($"{prefix}{program.GlyphCount}")) != -1)
            {
                return false;
            }
        }

        return face.FamilyName == family && face.Weight == weight && face.Italic == italic && face.GlyphCount == program.GlyphCount
            && Math.Abs(face.Ascent - program.Ascent) < tolerance && Math.Abs(face.Descent - program.Descent) < tolerance
            && Math.Abs(face.GetAdvance(glyph) - program.GetAdvanceWidth(glyph)) < tolerance && face.GetAdvance(-1) is 0
            && face.BuildOutline(1) is not null && face.BuildOutline(face.GlyphCount) is null && face.GetGlyph('A') == 1
            && face.GetGlyph(-1) == 0 && face.GetGlyph(int.MaxValue) == 0 && face.GetGlyph(0x10000 + seed) == 0 && face.GetGlyph('B') == 0
            && program.GetGlyphByUnicode(-1) == -1 && program.GetGlyphByName("g/"u8) == -1 && program.GetGlyphByName("g:"u8) == -1;
    });
}
