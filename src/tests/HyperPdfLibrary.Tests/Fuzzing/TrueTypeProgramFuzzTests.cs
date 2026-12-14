// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.TestAssets.Shaping;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph selection and the transforms of composite TrueType outlines.</summary>
public sealed class TrueTypeProgramFuzzTests
{
    /// <summary>The two high bits of a signed 2.14 value sit above its fraction.</summary>
    private const short One = 0x4000;

    /// <summary>When the maxp glyph count is zero, an OpenType CFF face uses the CharStrings count.</summary>
    [Test]
    public void EmptyMaxpCountUsesTheCffGlyphCount() => Gen.Byte.Sample(static seed =>
    {
        var source = PdfFontSource.OpenOrThrow(TestCffFont.Create(new() { CidKeyed = (seed & 1) == 1 }));
        var maxp = source.Font.Tables.Single(static entry => entry.Tag == SfntTags.Maxp);
        source.Font.Data.AsSpan(maxp.Offset + sizeof(uint), sizeof(ushort)).Clear();
        return TrueTypeProgram.TryParse(source.Font.Data, out var program) && program.HasCffOutlines && program.GlyphCount == source.GlyphCount;
    });

    /// <summary>A glyph the font does not hold is as wide as its CFF outlines say, or has no width without them.</summary>
    [Test]
    public void MissingGlyphsTakeTheirWidthFromTheOutlines() => Gen.Int[0, byte.MaxValue].Sample(static past =>
    {
        var source = PdfFontSource.OpenOrThrow(TestCffFont.Create(new()));
        return TrueTypeProgram.TryParse(source.Font.Data, out var outlines) && outlines.GetAdvanceWidth(outlines.GlyphCount + past) >= 0
            && TrueTypeProgram.TryParse(TestCompositeFont.Create([], true, null), out var plain) && plain.GetAdvanceWidth(plain.GlyphCount + past) == 0;
    });

    /// <summary>Composite offsets can be byte or word-sized and can be expressed before or after scaling.</summary>
    [Test]
    public void CompositeTransformsMoveTheBox() => Gen.Select(Gen.SByte, Gen.SByte, Gen.Bool).Sample(static (x, y, words) =>
    {
        foreach (var kind in new[] { 0, 0x08, 0x40, 0x80 })
        {
            foreach (var translation in new[] { 0, 0x02, 0x0802, 0x1802 })
            {
                var flags = kind | translation | (words ? 1 : 0);
                using var components = new MemoryStream();
                WriteWord(components, flags);
                WriteWord(components, 0);
                WriteOffsets(components, x, y, words);

                var a = 1F;
                var d = 1F;
                var b = 0F;
                if (kind != 0)
                {
                    WriteWord(components, One / sizeof(ushort));
                    a /= sizeof(ushort);
                    if (kind == 0x08)
                    {
                        d = a;
                    }
                    else
                    {
                        if (kind == 0x80)
                        {
                            b = 1;
                            WriteWord(components, One);
                            WriteWord(components, 0);
                        }

                        WriteWord(components, -One);
                        d = -1;
                    }
                }

                var dx = translation == 0 ? 0 : x;
                var dy = translation == 0 ? 0 : y;
                var scaled = translation == 0x0802;
                var tx = scaled ? a * dx : dx;
                var ty = scaled ? (b * dx) + (d * dy) : dy;
                var sink = Decode(components.ToArray(), words);
                var left = TestCompositeFont.Left;
                var right = TestCompositeFont.Right;
                var top = TestCompositeFont.Top;
                if (sink.Contours != 1 || !FuzzInputs.Near(sink.MinX, (a * left) + tx) || !FuzzInputs.Near(sink.MaxX, (a * right) + tx)
                    || !FuzzInputs.Near(sink.MinY, (b * left) + Math.Min(0, d * top) + ty) || !FuzzInputs.Near(sink.MaxY, (b * right) + Math.Max(0, d * top) + ty))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Composite recursion, incomplete components and missing children produce no invented contours.</summary>
    [Test]
    public void CompositeTermination() => Gen.Bool.Sample(static words =>
    {
        byte[] component = [0, 0x22, 0, 0, 0, 0];
        return Decode([], words).Contours == 0 && Decode([0, 0x02, 0, 1, 0, 0], words).Contours == 0
            && Decode([0, 0x02, 0, 0x02, 0, 0], words).Contours == 0 && Decode(component, words).Contours == 1
            && Decode([.. component, 0, 0x02, 0, 0, 0, 0], words).Contours == sizeof(ushort);
    });

    /// <summary>A symbol cmap can place a byte in any of four pages; a Mac Roman cmap uses the original code.</summary>
    [Test]
    public void SymbolAndMacCmaps() => Gen.Byte.Sample(static code =>
    {
        foreach (var page in new[] { 0, 0xF000, 0xF100, 0xF200 })
        {
            foreach (var mac in new[] { false, true })
            {
                byte[] cmap = [0, 0, 0, 1, 0, mac ? (byte)1 : (byte)0x03, 0, 0, 0, 0, 0, 0x0C, 0, 0x06, 0, 0x0C, 0, 0, 0, 0, 0, 1, 0, 1];
                BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(0x12), (ushort)((mac ? 0 : page) + code));
                if (!TrueTypeProgram.TryParse(TestCompositeFont.Create([], true, cmap), out var font) || font.HasSymbolCmap == mac || font.HasMacCmap != mac
                    || font.HasUnicodeCmap || !font.HasAnyCmap || font.HasGlyphNames || font.LookupSymbolCmap(code) != (mac ? 0 : 1)
                    || font.LookupMacCmap(code) != (mac ? 1 : 0) || font.GetGlyphByCharCode(code) != 1 || font.GetGlyphByCharCode((code + 1) & byte.MaxValue) >= 0
                    || font.GetAdvanceWidth(0) != 0 || font.GetGlyphByName("notAName"u8) >= 0)
                {
                    return false;
                }
            }
        }

        byte[] unicode = [0, 0, 0, 1, 0, 0x03, 0, 0x0A, 0, 0, 0, 0x0C, 0, 0x0C, 0, 0, 0, 0, 0, 0x1C, 0, 0, 0, 0, 0, 0, 0, 1,
            0, 1, 0, code, 0, 1, 0, code, 0, 0, 0, 1];
        var fullCode = 0x10000 + code;
        return TrueTypeProgram.TryParse(TestCompositeFont.Create([], false, unicode), out var full)
            && full.GetGlyphByUnicode(fullCode) == 1 && full.GetGlyphByCharCode(fullCode) == 1;
    });

    /// <summary>A generated face's public metrics and maps agree with its recorded character advances.</summary>
    [Test]
    public void PublicMetricsAndOutlines() => Gen.Byte.Sample(static seed =>
    {
        var ch = TestFont.Characters[seed % TestFont.Characters.Length];
        var glyph = TestFont.GlyphOf(ch);
        if (!TrueTypeProgram.TryParse(TestFont.Create(), out var face))
        {
            return false;
        }

        var sink = new OutlineRecorder();
        face.DecodeGlyph(-1, ref sink);
        face.DecodeGlyph(glyph, ref sink);
        return face.GetGlyphByUnicode(ch) == glyph && FuzzInputs.Near(face.GetAdvanceWidth(glyph), TestFont.AdvanceOf(ch)) && FuzzInputs.Near(face.UnitsPerEm, TestFont.UnitsPerEm)
            && face.FontMatrix == FontMatrix.FromScale(1 / (float)TestFont.UnitsPerEm) && !face.HasCffOutlines && FuzzInputs.Near(face.Ascent, TestFont.Ascender)
            && FuzzInputs.Near(face.Descent, TestFont.Descender) && FuzzInputs.Near(face.BoundingBox.Top, TestFont.Ascender) && face.GlyphCount == TestFont.Characters.Length + 1
            && face.LookupUnicodeCmap(ch) == glyph && face.LookupPostName("missing"u8) == 0 && !TrueTypeProgram.TryParse(Array.Empty<byte>(), out _)
            && (ch == ' ' ? sink.Contours == 0 : sink.Contours > 0);
    });

    /// <summary>Writes the component offsets with the width requested by the flag.</summary>
    /// <param name="output">The component being built.</param>
    /// <param name="x">The horizontal offset.</param>
    /// <param name="y">The vertical offset.</param>
    /// <param name="words">Whether to use signed words rather than signed bytes.</param>
    private static void WriteOffsets(Stream output, sbyte x, sbyte y, bool words)
    {
        if (words)
        {
            WriteWord(output, x);
            WriteWord(output, y);
        }
        else
        {
            output.WriteByte((byte)x);
            output.WriteByte((byte)y);
        }
    }

    /// <summary>Writes a signed or unsigned sixteen-bit field in font byte order.</summary>
    /// <param name="output">The component being built.</param>
    /// <param name="value">The field value.</param>
    private static void WriteWord(Stream output, int value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
        output.Write(bytes);
    }

    /// <summary>Decodes a composite record that follows an ordinary rectangular outline.</summary>
    /// <param name="body">The encoded components.</param>
    /// <param name="longOffsets">Whether the locations are stored in long form.</param>
    /// <returns>The outline emitted by the second glyph.</returns>
    private static OutlineRecorder Decode(byte[] body, bool longOffsets)
    {
        byte[] composite = [0xFF, 0xFF, .. new byte[GlyfOutline.HeaderSize - sizeof(short)], .. body];
        var sink = new OutlineRecorder();
        if (TrueTypeProgram.TryParse(TestCompositeFont.Create(composite, longOffsets, null), out var face))
        {
            face.DecodeGlyph(1, ref sink);
        }

        return sink;
    }
}
