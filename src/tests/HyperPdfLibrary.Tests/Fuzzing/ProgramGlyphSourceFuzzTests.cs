// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph-space transforms on embedded Type 1 outlines.</summary>
public sealed class ProgramGlyphSourceFuzzTests
{
    /// <summary>Only an entirely zero linear matrix uses the conventional font scale. Outline translation preserves the resulting extent.</summary>
    [Test]
    public void GlyphTransformsUseAllMatrixEntries() => Gen.Byte.Sample(static offset =>
    {
        var original = TestFontPrograms.Type1(out var split);
        string[] factors = ["0 0 0 0", "0.001 0 0 0", "0 0.001 0 0", "0 0 0.001 0", "0 0 0 0.001"];
        foreach (var factor in factors)
        {
            var clear = Encoding.ASCII.GetBytes($"/FontMatrix [{factor} 0 0] def currentfile eexec\n");
            byte[] data = [.. clear, .. original.AsSpan(split)];
            if (!Type1Program.TryParse(data, clear.Length, out var program))
            {
                return false;
            }

            var glyph = program.GetGlyphByName("A"u8);
            var source = new ProgramGlyphSource(program);
            var originalPath = source.BuildOutline(glyph);
            var moved = source.BuildOutline(glyph, Matrix3x2.CreateTranslation(offset + 1, -offset - 1));
            var expectedWidth = factor == factors[0] || program.FontMatrix.A > 0 ? program.GetAdvanceWidth(glyph) : 0;
            if (program.GetGlyphByName("cid0"u8) != 0 || !ReferenceEquals(source.Program, program) || source.IsSubstitute || source.GlyphCount != program.GlyphCount
                || !FuzzInputs.Near(source.GetAdvance(glyph), expectedWidth) || source.BuildOutline(-1) is not null || originalPath is null || moved is null
                || !FuzzInputs.Near(moved.Bounds.Left, originalPath.Bounds.Left + offset + 1) || !FuzzInputs.Near(moved.Bounds.Top, originalPath.Bounds.Top - offset - 1))
            {
                return false;
            }
        }

        return true;
    });
}
