// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks CFF charset, encoding and font dictionary lookup tables.</summary>
public sealed class CffCharsetsFuzzTests
{
    /// <summary>The first offset that cannot denote any predefined charset.</summary>
    private const int Custom = 3;

    /// <summary>The SID of the standard string A.</summary>
    private const byte SidA = 0x22;

    /// <summary>The last SID of the predefined Adobe charset.</summary>
    private const int LastAdobe = 228;

    /// <summary>List and range tables preserve the SID of each glyph and invert to the first glyph of a repeated CID.</summary>
    [Test]
    public void RangeAndListCharsetsAgree() => Gen.Byte.Sample(static first =>
    {
        byte[] list = [0, 0, 0, 0, 0, first, 0, first];
        var duplicate = CffCharsets.ReadCharset(list, Custom, Custom, false);
        var reverse = CffCharsets.InvertCharset(duplicate);
        byte[] shortRange = [1, 0, first, 1];
        byte[] longRange = [0, 0, 0, 0x02, 0, first, 0, 1];
        ushort[] expected = [0, first, (ushort)(first + 1)];
        return duplicate.AsSpan().SequenceEqual((ushort[])[0, first, first]) && reverse[first] == 1
            && CffCharsets.ReadCharset(shortRange, 0, Custom, true).SequenceEqual(expected)
            && CffCharsets.ReadCharset(longRange, Custom, Custom, false).SequenceEqual(expected)
            && CffCharsets.ReadCharset(shortRange, 0, Custom - 1, true).AsSpan().SequenceEqual(expected.AsSpan(0, Custom - 1))
            && CffCharsets.ReadCharset(shortRange, 0, Custom + 1, true)[^1] == 0
            && Array.TrueForAll(CffCharsets.ReadCharset([0xFF], 0, Custom, true), static value => value == 0);
    });

    /// <summary>A range extending past the final SID does not map excess glyphs to unrelated names.</summary>
    [Test]
    public void RangeCannotWrapToAnUnrelatedSid() => Gen.Byte.Sample(static extra =>
    {
        var charset = CffCharsets.ReadCharset([1, 0xFF, 0xFF, 0xFF], 0, Custom + 1 + extra, true);
        return charset[1] == ushort.MaxValue && !charset.AsSpan(1 + 1).ContainsAnyExcept((ushort)0);
    });

    /// <summary>Predefined tables cover only their defined glyphs, even when the font declares more.</summary>
    [Test]
    public void PredefinedTablesEndAtTheirLastGlyph() => Gen.Byte.Sample(static extra =>
    {
        var length = byte.MaxValue + extra + 1;
        var adobe = CffCharsets.ReadCharset([], 0, length, false);
        var expert = CffCharsets.ReadCharset([], 1, length, false);
        var subset = CffCharsets.ReadCharset([], Custom - 1, length, false);
        return adobe[LastAdobe] == LastAdobe && adobe[LastAdobe + 1] == 0
            && expert.AsSpan(0, CffStandardTables.ExpertCharset.Length).SequenceEqual(CffStandardTables.ExpertCharset)
            && subset.AsSpan(0, CffStandardTables.ExpertSubsetCharset.Length).SequenceEqual(CffStandardTables.ExpertSubsetCharset)
            && expert[^1] == 0 && subset[^1] == 0;
    });

    /// <summary>List and range FD selectors discard unknown dictionaries and ranges with no glyphs.</summary>
    [Test]
    public void FontDictionarySelection() => Gen.Byte.Sample(static seed =>
    {
        var fd = (byte)(seed | 1);
        byte[] list = [0, 0, fd, fd, 0];
        byte[] ranges = [0, 0x03, 0, 0x02, 0, 0, fd, 0, 0x02, 0, 0, 1];
        byte[] expected = [fd, fd, 0];
        return CffCharsets.ReadFdSelect(list, 1, Custom, fd + 1).SequenceEqual(expected)
            && CffCharsets.ReadFdSelect(ranges, 1, Custom, fd + 1).SequenceEqual(expected)
            && Array.TrueForAll(CffCharsets.ReadFdSelect(list, 1, Custom, fd), static value => value == 0)
            && Array.TrueForAll(CffCharsets.ReadFdSelect([], -1, Custom, fd), static value => value == 0)
            && Array.TrueForAll(CffCharsets.ReadFdSelect([0, 1], 1, Custom, fd), static value => value == 0);
    });

    /// <summary>Custom encodings map listed and ranged codes and apply only supplements that identify a glyph.</summary>
    [Test]
    public void SupplementAndRangeCodes() => Gen.Byte.Sample(static code =>
    {
        var program = CffProgramTests.Parse();
        var missing = (byte)(code ^ 1);
        byte[] supplement = [0, 0, 0x80, 0, 0x02, code, 0, SidA, missing, 0xFF, 0xFF];
        var list = CffCharsets.ReadEncoding(supplement, Custom - 1, program);
        var range = CffCharsets.ReadEncoding([0, 0, 1, 1, code, byte.MaxValue], Custom - 1, program);
        var shortRange = CffCharsets.ReadEncoding([0, 0, 1, 1, code, 0], Custom - 1, program);
        var crowded = CffCharsets.ReadEncoding([0, 0, 0, 0x05, code, code, code, missing, missing], Custom - 1, program);
        return list[code] == 1 && list[missing] == -1 && range[code] == 1 && shortRange[code] == 1
            && crowded[code] == program.GlyphCount - 1 && crowded[missing] == -1
            && CffCharsets.ReadEncoding([], 0, program)['A'] == 1 && CffCharsets.ReadEncoding([], 1, program).Length == FontEncodings.CodeCount;
    });

    /// <summary>Offsets outside a table are reported as PDF format errors.</summary>
    [Test]
    public void OffsetsMustFit() => Gen.Byte.Sample(static seed =>
    {
        var far = seed + Custom;
        var program = CffProgramTests.Parse();
        return Rejects(static () => CffCharsets.ReadCharset([], -1, 1, false)) && Rejects(() => CffCharsets.ReadCharset([], far, 1, false))
            && Rejects(static () => CffCharsets.ReadCharset([], 0, 1, true)) && Rejects(() => CffCharsets.ReadEncoding([], -1, program))
            && Rejects(() => CffCharsets.ReadEncoding([], far, program)) && Rejects(() => CffCharsets.ReadFdSelect([], -far, 1, 1))
            && Rejects(() => CffCharsets.ReadFdSelect([], far, 1, 1));
    });

    /// <summary>Checks a format error without accepting indexing failures.</summary>
    /// <param name="read">The lookup table reader.</param>
    /// <returns>Whether it reported a format error.</returns>
    private static bool Rejects(Action read)
    {
        try
        {
            read();
            return false;
        }
        catch (PdfException ex) when (ex.Error == PdfError.Format)
        {
            return true;
        }
    }
}
