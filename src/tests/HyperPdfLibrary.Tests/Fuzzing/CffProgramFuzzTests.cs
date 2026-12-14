// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts;
using EmbeddedCffFontTests = HyperPdfLibrary.Tests.Fonts.Embedding.EmbeddedCffFontTests;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks lookup, advance and outline APIs of name-keyed and CID-keyed CFF programs.</summary>
public sealed class CffProgramFuzzTests
{
    /// <summary>The generated character sets have a selectable number of glyphs before A.</summary>
    private const int MinimumHighGlyph = short.MaxValue + 1;

    /// <summary>Unused CIDs between real entries do not alias the notdef glyph.</summary>
    [Test]
    public void UnassignedCidsAreNotGlyphZero() => Gen.Byte.Sample(static seed =>
    {
        var hole = 1 + (seed % (TestFontPrograms.CidA - 1));
        return CffProgram.TryParse(TestFontPrograms.CidCff(), out var program) && program.GetGlyphByCid(0) == 0
            && program.GetGlyphByCid(TestFontPrograms.CidA) > 0 && program.GetGlyphByCid(hole) == -1;
    });

    /// <summary>A missing glyph never has an advance, outline or name; named glyphs can recover their original index.</summary>
    [Test]
    public void GlyphLookupsAndOutlines() => Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (cid, accents, seed) =>
    {
        var bytes = TestCffFont.Create(new() { CidKeyed = cid, Accents = accents });
        var data = EmbeddedCffFontTests.CffOf(bytes);
        if (!CffProgram.TryParse(data, out var program) || program.IsCidKeyed != cid || program.UnitsPerEm <= 0)
        {
            return false;
        }

        var glyph = seed % program.GlyphCount;
        var name = program.GetGlyphName(glyph);
        var sink = new OutlineRecorder();
        program.DecodeGlyph(-1, ref sink);
        if (sink.Commands.Count != 0 || program.GetAdvanceWidth(-1) is not 0 || !program.GetGlyphName(-1).IsEmpty
            || program.GetGlyphByCid(int.MaxValue) != -1 || program.GetGlyphByCharCode(int.MaxValue) != -1)
        {
            return false;
        }

        program.DecodeGlyph(glyph, ref sink);
        var numbered = Encoding.ASCII.GetBytes($"glyph{glyph}");
        return (cid ? name.IsEmpty : program.GetGlyphByName(name) == glyph) && program.GetGlyphByName(numbered) == glyph
            && program.GetAdvanceWidth(glyph) >= 0 && program.GetGlyphByCid(0) == 0 && program.GetGlyphBySid(-1) == -1
            && program.GetGlyphByCharCode(cid ? 0 : 'e') >= 0
            && program.GetGlyphByName("cid0"u8) == 0 && program.GetGlyphByName([]) == -1 && program.GetGlyphByName("gid123456"u8) == -1;
    });

    /// <summary>A standard encoding and an encoding supplement can refer to glyphs throughout a sixteen-bit INDEX.</summary>
    [Test]
    public void EncodingsPreserveLargeGlyphIds() => Gen.Byte.Sample(EncodingPreservesGlyph, iter: 1);

    /// <summary>Font dictionary and top-level matrices combine, and accented endchar applies only to named fonts.</summary>
    [Test]
    public void CidMatricesAndAccentDispatch() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, outer, inner) =>
    {
        var scale = seed + 1;
        var matrix = new CharstringWriter(false).Numbers(scale, 0, 0, scale, 0, 0).EscapeOp(0x07).ToArray();
        var dicts = CffProgramTests.Index(matrix);
        var code = new CharstringWriter(false).Numbers(seed, 0, 'A', 'A').Op(0x0E).ToArray();
        var codes = CffProgramTests.Index(code, code);
        byte[] data = [0, 0, 1, .. dicts, .. codes];
        var index = CffIndex.Read(data, 0x03 + dicts.Length, out _);
        var top = CffTopDict.Default with { IsCid = true, FdArray = inner ? 0x03 : -1, Matrix = outer ? FontMatrix.FromScale(scale) : null };
        var program = new CffProgram(data, top, new(index, default, default));
        var recorder = new OutlineRecorder();
        program.DecodeGlyph(1, ref recorder);
        var single = inner || outer ? FontMatrix.FromScale(scale) : FontMatrix.Default;
        var combined = inner && outer ? FontMatrix.FromScale(scale * scale) : single;
        var named = CffProgramTests.Parse();
        named.DecodeGlyph(named.GetGlyphByName("Aacute"u8), ref recorder);
        var missing = new byte[0x0C];
        missing[0] = 1;
        missing[sizeof(ushort)] = sizeof(uint);
        return program.FontMatrix == combined && recorder.Contours > 1 && program.GetGlyphByCid(1) == 1
            && !CffProgram.TryParse(missing, out _) && named.GetGlyphByCid(-1) == -1 && program.GetGlyphByName("cid1"u8) == 1;
    });

    /// <summary>Checks the encoded index near a generated high glyph number.</summary>
    /// <param name="extra">The offset from the first large glyph.</param>
    /// <returns>Whether both code mappings kept the full glyph number.</returns>
    private static bool EncodingPreservesGlyph(byte extra)
    {
        const byte sidA = 0x22;
        const byte sidB = 0x23;
        var glyph = MinimumHighGlyph + extra;
        byte[] header = [1, 0, 0x04, 1];
        var names = CffProgramTests.Index("Test"u8.ToArray());
        byte[] emptyIndexes = [0, 0, 0, 0];
        var charset = new byte[1 + (glyph * sizeof(ushort))];
        charset[^1] = sidA;
        charset[sizeof(ushort)] = sidB;
        charset[sizeof(ushort) + sizeof(ushort)] = sidB;
        var charsetOffset = header.Length + names.Length + CffProgramTests.Index(CffProgramTests.TopDict(0, 0, 0, 0)).Length + emptyIndexes.Length;
        var top = CffProgramTests.Index(CffProgramTests.TopDict(charsetOffset, charsetOffset + charset.Length, 0, 0));
        var charStrings = new byte[sizeof(ushort) + 1 + glyph + 1 + 1];
        BinaryPrimitives.WriteUInt16BigEndian(charStrings, (ushort)(glyph + 1));
        charStrings.AsSpan(sizeof(ushort)).Fill(1);
        byte[] bytes = [.. header, .. names, .. top, .. emptyIndexes, .. charset, .. charStrings];
        if (!CffProgram.TryParse(bytes, out var program))
        {
            return false;
        }

        var supplements = CffCharsets.ReadEncoding([0, 0, 0x80, 0, 1, extra, 0, sidA], sizeof(ushort), program);
        return program.GetGlyphByCharCode('B') == 1 && program.GetGlyphByCharCode('A') == glyph && supplements[extra] == glyph;
    }
}
