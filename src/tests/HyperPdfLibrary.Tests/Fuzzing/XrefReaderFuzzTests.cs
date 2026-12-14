// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks classic and stream cross-reference entries against the object numbers and locations that were written.</summary>
public sealed class XrefReaderFuzzTests
{
    /// <summary>An index missing its count.</summary>
    private const string OddIndex = "odd";

    /// <summary>A location with its sign bit set.</summary>
    private const string WideOffset = "offset";

    /// <summary>A generation with its sign bit set.</summary>
    private const string WideGeneration = "generation";

    /// <summary>A positive generation too large for an integer.</summary>
    private const string LongGeneration = "wide";

    /// <summary>A complete one-entry subsection.</summary>
    private const string ValidRange = "normal";

    /// <summary>The number of fields in a stream entry.</summary>
    private const int Fields = 3;

    /// <summary>The largest width that fits the 64-bit entry reader.</summary>
    private const int MaxWidth = sizeof(long);

    /// <summary>A cross-reference stream can be the newest section in both normal and strict opens, without any classic cross-reference table.</summary>
    [Test]
    public void StreamRootsDoNotNeedAClassicTrailer() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (context, strict) =>
        {
            const string header = "%PDF-1.7\n";
            const string stream = "1 0 obj\n<< /Type /XRef /Size 1 /Root 2 0 R /W [0 1 0] /Length 1 >>\nstream\nX\nendstream\nendobj\n";
            using var budget = FuzzInputs.Budget();
            using var source = new MemoryPdfByteSource(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{header}{stream}startxref\n{header.Length}\n%%EOF")));
            var table = new XrefTable();
            using var store = new PdfObjectStore(source, false, table) { Context = context ? new(null, null, !strict, false, PdfLimits.MaxDecodedLength, budget.Token) : null };
            return XrefReader.TryRead(source, store, table) && table.UsesXrefStreams && table.Trailer!.GetRaw(KnownName.Root).IsReference;
        });

    /// <summary>Bad sizes, unpaired indices, truncated entries and fields too large for their signed destinations are format errors.</summary>
    [Test]
    public void StreamRangesAndUnsignedFieldsCannotOverflow() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(
                "size",
                "large",
                OddIndex,
                "start",
                "count",
                "many",
                "short",
                "zero",
                WideOffset,
                WideGeneration,
                LongGeneration,
                ValidRange)),
            Gen.Byte)).Sample(static (kind, location) =>
        {
            var size = kind switch { "size" => -1, "large" => PdfLimits.MaxObjectNumber + 1, _ => 1 };
            var first = kind == "start" ? -1 : 0;
            var count = kind switch { "count" => -1, "many" => PdfLimits.MaxObjectNumber + 1, _ => 1 };
            var entries = new PdfArray(null, [PdfValue.FromInteger(first)]);
            if (kind != OddIndex)
            {
                entries.Add(PdfValue.FromInteger(count));
            }

            int[] widths = kind switch
            {
                WideOffset => [0, MaxWidth, 0],
                WideGeneration or LongGeneration => [0, 0, MaxWidth],
                "zero" => [0, 0, 0],
                _ => [0, 1, 0],
            };
            byte[] bytes = kind switch
            {
                WideOffset or WideGeneration => [0xff, 0, 0, 0, 0, 0, 0, 0],
                LongGeneration => [0, 0, 0, 1, 0, 0, 0, 0],
                "short" => [],
                _ => [location],
            };
            using var budget = FuzzInputs.Budget();
            try
            {
                XrefReader.ValidateStreamHeader(size, entries);
                XrefReader.ReadStreamSubsections(bytes, widths, size, entries, new(), true, budget.Token);
                return kind == ValidRange;
            }
            catch (PdfException ex) when (ex.Error == PdfError.Format)
            {
                return kind != ValidRange;
            }
        });

    /// <summary>The newest trailer keeps its own keys and inherits missing ones, not obsolete section links. A prefix can make offsets relative to the header.</summary>
    [Test]
    public void OlderSectionsSupplyOnlyMissingTrailerKeys() =>
        Gen.Select(Gen.Int[1, FuzzInputs.MaximumTokens], Gen.Bool, Gen.Bool).Sample(static (padding, relative, hybrid) =>
        {
            var prefix = $"{new string('x', padding)}\n";
            const string header = "%PDF-1.7\n";
            const string old = "xref\n0 0\ntrailer\n<< /Root 1 0 R /Size 9 /Info 4 0 R /Prev -1 /XRefStm -1 >>\n";
            var older = header.Length + (relative ? 0 : prefix.Length);
            var last = string.Create(
                CultureInfo.InvariantCulture,
                $"xref\n0 0\ntrailer\n<< /Size 1 {(hybrid ? "/XRefStm" : "/Prev")} {older} >>\nstartxref\n{older + old.Length}\n%%EOF");
            using var bytes = new MemoryPdfByteSource(Encoding.ASCII.GetBytes(prefix + header + old + last));
            var table = new XrefTable();
            using var budget = FuzzInputs.Budget();
            using var store = new PdfObjectStore(bytes, false, table) { HeaderOffset = prefix.Length, Context = new(null, null, true, !hybrid, PdfLimits.MaxDecodedLength, budget.Token) };
            return XrefReader.TryRead(bytes, store, table) && table.OffsetBase == (relative ? prefix.Length : 0)
                && table.Trailer!.GetInt32(KnownName.Size) == 1 && table.Trailer.ContainsKey(KnownName.Info)
                && table.Trailer.ContainsKey(KnownName.XRefStm) == hybrid && table.Trailer.ContainsKey(KnownName.Prev) != hybrid;
        });

    /// <summary>The classic table uses ten offset digits and five generation digits, but the reader also accepts whitespace-separated numbers.</summary>
    [Test]
    public void ClassicEntriesPreserveLocationAndGeneration() =>
        Gen.Select(Gen.UShort, Gen.UShort, Gen.Bool, Gen.Bool).Sample(static (offset, generation, fixedWidth, live) =>
        {
            var fields = fixedWidth ? string.Create(CultureInfo.InvariantCulture, $"{offset:D10} {generation:D5}") : string.Create(CultureInfo.InvariantCulture, $"{offset}\t{generation}");
            var entry = Encoding.ASCII.GetBytes($"1 1\n{fields} {(live ? "n" : "f")}                \n");
            var table = new XrefTable();
            if (!XrefReader.ReadEntries(entry, table))
            {
                return false;
            }

            table.CommitFree();
            return table.GetType(1) == (live && offset != 0 ? XrefEntryType.InFile : XrefEntryType.Free)
                && table.GetFreeGeneration(1) == (live ? 0 : generation) && table.GetLocation(1) == (live ? offset : 0);
        });

    /// <summary>Subsections cannot point outside the table, end halfway through an entry, or put nonnumeric tokens in numeric fields.</summary>
    [Test]
    public void InvalidClassicSubsectionsAreRejected() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("-1 1", "1 -1", "false 1", "1 false", "2147483647 1", "1 1")),
            Gen.Const(shape.Pick(string.Empty, "null 0 n", "0 false n", "0 1 false")))).Sample(static (header, entry) =>
        {
            var data = Encoding.ASCII.GetBytes($"{header}\n{entry}                     \n");
            return !XrefReader.ReadEntries(data, new());
        });

    /// <summary>A classic table needs both decimal row fields and a trailer. Missing either cannot create a valid section.</summary>
    [Test]
    public void ClassicTablesRequireATrailerAndDecimalFields() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (badOffset, trailer) =>
        {
            var fields = badOffset ? "x000000001 00000" : "0000000001 x0000";
            var text = $"%PDF-1.7\nxref\n1 1\n{fields} n \n{(trailer ? "trailer << /Root 1 0 R >>" : string.Empty)}\nstartxref\n9\n%%EOF";
            using var bytes = new MemoryPdfByteSource(Encoding.ASCII.GetBytes(text));
            var table = new XrefTable();
            using var store = new PdfObjectStore(bytes, false, table);
            return !XrefReader.TryRead(bytes, store, table);
        });

    /// <summary>Only valid rows enter the table. Recovery consumes the bytes of a misplaced row so the next row stays aligned.</summary>
    [Test]
    public void StreamIndexesSelectTheirOwnEntries() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Byte,
            Gen.Const(shape.Pick((byte)0, (byte)1, (byte)XrefEntryType.Compressed)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (location, kind, misplaced, recovery) =>
        {
            const int size = 3;
            var index = new PdfArray(null, [PdfValue.FromInteger(misplaced ? size + 1 : 1), PdfValue.FromInteger(1), PdfValue.FromInteger(size - 1), PdfValue.FromInteger(1)]);
            var table = new XrefTable();
            using var budget = FuzzInputs.Budget();
            try
            {
                XrefReader.ValidateStreamHeader(size, index);
                XrefReader.ReadStreamSubsections([kind, location, 1, 1, location, 0], [1, 1, 1], size, index, table, recovery, budget.Token);
            }
            catch (PdfException exception) when (exception.Error == PdfError.Format)
            {
                return misplaced && !recovery;
            }

            table.CommitFree();
            return (!misplaced || recovery) && table.GetType(size - 1) == XrefEntryType.InFile && table.GetLocation(size - 1) == location
                && table.GetType(1) == (misplaced ? XrefEntryType.Free : (XrefEntryType)kind);
        });

    /// <summary>Each cross-reference field is between zero and eight bytes wide, and there must be exactly three fields.</summary>
    [Test]
    public void FieldWidthsAndSubsectionHeadersAreBounded() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Range(-1, 1)),
            Gen.Byte,
            Gen.Const(shape.Pick(0, 1, Fields)),
            Gen.Const(shape.Flag()))).Sample(static (side, extra, length, absent) =>
        {
            // A width below, inside or above the readable ones.
            var width = side switch
            {
                < 0 => -1 - extra,
                0 => extra % (MaxWidth + 1),
                _ => MaxWidth + 1 + extra,
            };
            var source = absent ? null : new PdfArray(null, Enumerable.Repeat(PdfValue.FromInteger(width), length).ToArray());
            Span<int> widths = stackalloc int[Fields];
            try
            {
                XrefReader.ReadWidths(source, widths);
                return !absent && length == Fields && width is >= 0 and <= MaxWidth && widths.IndexOfAnyExcept(width) < 0;
            }
            catch (PdfException exception) when (exception.Error == PdfError.Format)
            {
                return absent || length != Fields || width is < 0 or > MaxWidth;
            }
        });
}
