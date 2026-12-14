// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Type 1 font files with generated metrics, encodings and glyph choices.</summary>
public sealed class Type1ProgramFuzzTests
{
    /// <summary>The same charstrings yield identical outlines, names and advances in each file envelope.</summary>
    [Test]
    public void PfaAndPfbHaveIdenticalGlyphs() => Gen.Byte.Sample(static seed =>
    {
        var formats = Type1ProgramTests.EncodedFiles();
        if (!Type1Program.TryParse(formats[0], out var reference))
        {
            return false;
        }

        var glyph = seed % reference.GlyphCount;
        var expected = new OutlineRecorder();
        reference.DecodeGlyph(glyph, ref expected);
        foreach (var file in formats)
        {
            if (!Type1Program.TryParse(file, seed, out var program) || program.GlyphCount != reference.GlyphCount
                || program.FontMatrix != reference.FontMatrix || program.BoundingBox != reference.BoundingBox
                || program.UnitsPerEm - reference.UnitsPerEm is not 0 || !program.GetGlyphName(glyph).SequenceEqual(reference.GetGlyphName(glyph))
                || program.GetAdvanceWidth(glyph) - reference.GetAdvanceWidth(glyph) is not 0 || program.GetGlyphByCharCode('A') != reference.GetGlyphByName("A"u8))
            {
                return false;
            }

            var actual = new OutlineRecorder();
            program.DecodeGlyph(-1, ref actual);
            program.DecodeGlyph(glyph, ref actual);
            if (!actual.Commands.SequenceEqual(expected.Commands) || program.GetGlyphByCharCode(-1) != -1 || !program.GetGlyphName(-1).IsEmpty || program.GetAdvanceWidth(-1) is not 0)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Standard encoding and unencrypted glyphs inside eexec retain a generated width and endpoint.</summary>
    [Test]
    public void GeneratedPrivateDictionary() => Gen.Select(Gen.Short, Gen.Bool).Sample(static (width, zeroScale) =>
    {
        var header = Encoding.ASCII.GetBytes($"%!FontType1\n/Encoding StandardEncoding def /FontMatrix [{(zeroScale ? "0" : "0.001")} 0 0 0.001 0 0] def\ncurrentfile eexec\n");
        var glyph = new CharstringWriter(true).Numbers(0, width).Op(0x0D).Numbers(1, 0).Op(0x15).Numbers(1, 1).Op(0x05).Op(0x0E).ToArray();
        var entries = "/lenIV -1 def /CharStrings 2 dict dup begin /.notdef 1 RD "u8;
        var glyphEntry = Encoding.ASCII.GetBytes($" ND /A {glyph.Length} RD ");
        byte[] privatePart = [.. entries, 0x0E, .. glyphEntry, .. glyph, .. " ND end"u8];
        var file = Type1ProgramTests.EncryptedFont(header, privatePart);
        if (!Type1Program.TryParse(file, header.Length, out var program))
        {
            return false;
        }

        var actual = new OutlineRecorder();
        program.DecodeGlyph(1, ref actual);
        return program.GetGlyphByCharCode('A') == 1 && program.GetAdvanceWidth(1) - width is 0
            && program.UnitsPerEm > 0 && actual.Commands.SequenceEqual(["M 1 0", "L 2 1", "Z"]);
    });
}
