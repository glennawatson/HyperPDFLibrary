// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a damaged or unusual embedded program is either cut down to a smaller stream or left alone.</summary>
public sealed class CffProgramSubsetterFuzzTests
{
    /// <summary>The number of generated programs to cut.</summary>
    private const int Samples = 1500;

    /// <summary>The size of the sfnt header.</summary>
    private const int HeaderSize = 12;

    /// <summary>The size of one table record.</summary>
    private const int RecordSize = 16;

    /// <summary>The offset of the table count.</summary>
    private const int CountOffset = 4;

    /// <summary>The offset of a record's table offset.</summary>
    private const int RecordOffset = 8;

    /// <summary>The offset of a record's table length.</summary>
    private const int RecordLength = 12;

    /// <summary>The size of the licence table.</summary>
    private const int LicenceSize = 10;

    /// <summary>The offset of the embedding flags.</summary>
    private const int FlagsOffset = 8;

    /// <summary>The flag that forbids subsetting.</summary>
    private const ushort NoSubsetting = 0x0100;

    /// <summary>A glyph number beyond the bit table.</summary>
    private const int HugeGlyph = 2_000_000;

    /// <summary>A record offset outside any font.</summary>
    private const uint FarAway = 0x7FFFFFFF;

    /// <summary>The CFF table tag.</summary>
    private const uint CffTag = 0x43464620;

    /// <summary>The head table tag.</summary>
    private const uint HeadTag = 0x68656164;

    /// <summary>The licence table tag.</summary>
    private const uint LicenceTag = 0x4F532F32;

    /// <summary>The signature table tag, which subsetting drops.</summary>
    private const uint SignatureTag = 0x44534947;

    /// <summary>What is wrong or unusual about a program.</summary>
    private enum Change
    {
        /// <summary>The program is as built.</summary>
        None = 0,

        /// <summary>The bare program inside the font.</summary>
        Bare = 1,

        /// <summary>A font that claims TrueType outlines.</summary>
        TrueTypeVersion = 2,

        /// <summary>No outline table.</summary>
        NoOutlines = 3,

        /// <summary>A damaged outline table.</summary>
        DamagedOutlines = 4,

        /// <summary>A damaged bare program.</summary>
        DamagedBare = 5,

        /// <summary>No head table.</summary>
        NoHead = 6,

        /// <summary>A licence that forbids subsetting.</summary>
        Forbidden = 7,

        /// <summary>A licence that allows subsetting.</summary>
        Allowed = 8,

        /// <summary>A signature table.</summary>
        Signed = 9,

        /// <summary>A directory that claims more tables than fit.</summary>
        TooManyTables = 10,

        /// <summary>A table outside the font.</summary>
        TableOutside = 11,

        /// <summary>A table longer than the font.</summary>
        TableTooLong = 12,

        /// <summary>A program too short to be a font.</summary>
        Tiny = 13,

        /// <summary>A header that claims a table and stops.</summary>
        HeaderOnly = 14,

        /// <summary>A licence table too short to hold the flags.</summary>
        ShortLicence = 15,
    }

    /// <summary>A result is a new compressed stream; anything else leaves the program alone.</summary>
    [Test]
    public void EveryProgramIsCutDownOrLeftAlone() =>
        Gen.Select(Gen.Enum<Change>(), Gen.Byte.Array[0, TestFont.Characters.Length], Gen.Bool, Gen.Bool).Sample(
            static (change, shown, beyond, packed) =>
            {
                var data = Program(change);
                using var glyphs = new CodeBitSet();
                _ = glyphs.Add(0);
                foreach (var glyph in shown)
                {
                    _ = glyphs.Add(TestFont.GlyphOf(TestFont.Characters[glyph % TestFont.Characters.Length]));
                }

                if (beyond)
                {
                    _ = glyphs.Add(HugeGlyph);
                }

                var result = CffProgramSubsetter.Subset(Stream(data, packed), glyphs, "ABCDEF+Cut", new(), CancellationToken.None);
                return result is null || result.Dictionary.GetName(KnownName.Filter).Is(KnownName.FlateDecode);
            },
            iter: Samples);

    /// <summary>Wraps a program in a stream, stored plain or packed tighter than the writer can manage.</summary>
    /// <param name="data">The program.</param>
    /// <param name="packed">Whether to store it compressed with Brotli.</param>
    /// <returns>The stream.</returns>
    private static PdfStream Stream(byte[] data, bool packed)
    {
        var dictionary = new PdfDictionary(null);
        if (!packed)
        {
            return new(dictionary, data);
        }

        var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
        if (!BrotliEncoder.TryCompress(data, buffer, out var written))
        {
            return new(dictionary, data);
        }

        dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.BrotliDecode));
        return new(dictionary, buffer[..written]);
    }

    /// <summary>Builds the program for a change.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Program(Change change)
    {
        var font = TestCffFont.Create(new());
        return change switch
        {
            Change.Bare => TestCffFont.ExtractProgram(font),
            Change.DamagedBare => TestCffFont.ExtractProgram(font)[..HeaderSize],
            Change.Tiny => font[..CountOffset],
            Change.HeaderOnly => Patched(font[..HeaderSize], CountOffset, (ushort)1),
            Change.TooManyTables => Patched(font, CountOffset, ushort.MaxValue),
            Change.TableOutside => Patched(font, HeaderSize + RecordOffset, FarAway),
            Change.TableTooLong => Patched(font, HeaderSize + RecordLength, FarAway),
            _ => Rebuilt(font, change),
        };
    }

    /// <summary>Overwrites a number in a copy of a font.</summary>
    /// <param name="font">The font.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="value">The value.</param>
    /// <returns>The copy.</returns>
    private static byte[] Patched(byte[] font, int offset, ushort value)
    {
        var copy = (byte[])font.Clone();
        BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(offset), value);
        return copy;
    }

    /// <summary>Overwrites a long number in a copy of a font.</summary>
    /// <param name="font">The font.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="value">The value.</param>
    /// <returns>The copy.</returns>
    private static byte[] Patched(byte[] font, int offset, uint value)
    {
        var copy = (byte[])font.Clone();
        BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(offset), value);
        return copy;
    }

    /// <summary>Writes the font again with a table removed, added or damaged.</summary>
    /// <param name="font">The source font.</param>
    /// <param name="change">The change.</param>
    /// <returns>The new font.</returns>
    private static byte[] Rebuilt(byte[] font, Change change)
    {
        var tables = Tables(font);
        Edit(tables, change);
        var head = HeaderSize + (tables.Count * RecordSize);
        var file = new List<byte>(new byte[head]);
        var version = change == Change.TrueTypeVersion ? 0x00010000U : BinaryPrimitives.ReadUInt32BigEndian(font);
        var records = new byte[head];
        BinaryPrimitives.WriteUInt32BigEndian(records, version);
        BinaryPrimitives.WriteUInt16BigEndian(records.AsSpan(CountOffset), (ushort)tables.Count);
        for (var i = 0; i < tables.Count; i++)
        {
            var record = records.AsSpan(HeaderSize + (i * RecordSize));
            BinaryPrimitives.WriteUInt32BigEndian(record, tables[i].Tag);
            BinaryPrimitives.WriteUInt32BigEndian(record[RecordOffset..], (uint)file.Count);
            BinaryPrimitives.WriteUInt32BigEndian(record[RecordLength..], (uint)tables[i].Data.Length);
            file.AddRange(tables[i].Data);
        }

        var bytes = file.ToArray();
        records.CopyTo(bytes, 0);
        return bytes;
    }

    /// <summary>Removes, adds or damages a table.</summary>
    /// <param name="tables">The tables.</param>
    /// <param name="change">The change.</param>
    private static void Edit(List<Table> tables, Change change)
    {
        if (change is Change.NoOutlines or Change.NoHead)
        {
            var gone = change == Change.NoHead ? HeadTag : CffTag;
            _ = tables.RemoveAll(table => table.Tag == gone);
        }

        if (change == Change.DamagedOutlines)
        {
            var at = tables.FindIndex(static table => table.Tag == CffTag);
            tables[at] = tables[at] with { Data = tables[at].Data[..HeaderSize] };
        }

        if (change is Change.Forbidden or Change.Allowed or Change.ShortLicence)
        {
            _ = tables.RemoveAll(static table => table.Tag == LicenceTag);
            tables.Add(new(LicenceTag, Licence(change)));
        }

        if (change == Change.Signed)
        {
            tables.Add(new(SignatureTag, new byte[RecordSize]));
        }
    }

    /// <summary>Builds a licence table.</summary>
    /// <param name="change">Whether it forbids subsetting, allows it, or is too short to say.</param>
    /// <returns>The table.</returns>
    private static byte[] Licence(Change change)
    {
        var licence = new byte[change == Change.ShortLicence ? FlagsOffset : LicenceSize];
        if (change == Change.Forbidden)
        {
            BinaryPrimitives.WriteUInt16BigEndian(licence.AsSpan(FlagsOffset), NoSubsetting);
        }

        return licence;
    }

    /// <summary>Reads a font's tables.</summary>
    /// <param name="font">The font.</param>
    /// <returns>The tables.</returns>
    private static List<Table> Tables(byte[] font)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(CountOffset));
        var tables = new List<Table>(count);
        for (var i = 0; i < count; i++)
        {
            var record = font.AsSpan(HeaderSize + (i * RecordSize));
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[RecordOffset..]);
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(record[RecordLength..]);
            tables.Add(new(BinaryPrimitives.ReadUInt32BigEndian(record), font.AsSpan(offset, length).ToArray()));
        }

        return tables;
    }

    /// <summary>One table of a font.</summary>
    /// <param name="Tag">The tag.</param>
    /// <param name="Data">The bytes.</param>
    private sealed record Table(uint Tag, byte[] Data);
}
