// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Robustness;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Generates hint tables of every shape for a real linearized file, then damages one field or cuts the data, and checks the
/// reader accepts exactly the undamaged tables.
/// </summary>
public sealed class PdfLinearizationTableFuzzTests
{
    /// <summary>The widest packed field.</summary>
    private const int Wide = 32;

    /// <summary>The widest content or numerator field generated.</summary>
    private const int Narrow = 8;

    /// <summary>The number of shared groups of the file.</summary>
    private const int Groups = 4;

    /// <summary>The bits an identifier of the last group needs.</summary>
    private const int IdentifierBits = 2;

    /// <summary>The longest outline length generated.</summary>
    private const int LongestOutline = 100;

    /// <summary>The widest random length of a hint stream part.</summary>
    private const byte LongestPart = 32;

    /// <summary>The largest number of pages a faulted file has.</summary>
    private const int PageCounts = 3;

    /// <summary>The number of file faults tried.</summary>
    private const int FileSamples = 400;

    /// <summary>The hint ranges of a file with two.</summary>
    private const int RangeCount = 2;

    /// <summary>The objects of the linearized file that are dictionaries: the second page, the tree, the catalog, the first page and the header.</summary>
    private static readonly int[] NotHintStreams = [1, 3, 4, 5, 7];

    /// <summary>Widths, sharing, signatures and the outline of a valid table.</summary>
    private static readonly Gen<HintShape> Shapes = Gen.Select(
        Gen.Select(Gen.Int[0, Wide], Gen.Int[0, Wide], Gen.Int[0, Wide], Gen.Int[0, Wide]),
        Gen.Select(Gen.Int[0, Narrow], Gen.Int[0, Narrow], Gen.Int[0, Narrow], Gen.Int[0, Wide], Gen.Int[0, Wide]),
        Gen.Select(Gen.UInt[0, IdentifierBits], Gen.UInt[0, IdentifierBits], Gen.Bool.Array[Groups], Gen.Bool),
        Gen.Select(Gen.Int[0, IdentifierBits], Gen.UInt, Gen.UInt[1, LongestOutline]),
        static (page, narrow, sharing, outline) => new HintShape(
            page.Item1,
            page.Item2,
            page.Item3,
            page.Item4,
            narrow.Item1,
            narrow.Item2,
            narrow.Item3,
            narrow.Item4,
            narrow.Item5,
            sharing.Item1,
            sharing.Item2,
            sharing.Item3,
            sharing.Item4,
            outline.Item1,
            outline.Item2,
            outline.Item3));

    /// <summary>One thing that is wrong with a table, in the order the parts of the table are written.</summary>
    private enum HintFault
    {
        /// <summary>Nothing is wrong.</summary>
        None = 0,

        /// <summary>No least object count.</summary>
        NoObjects = 1,

        /// <summary>No first object location.</summary>
        NoFirstLocation = 2,

        /// <summary>No least page length.</summary>
        NoPageLength = 3,

        /// <summary>A field wider than 32 bits.</summary>
        WideField = 4,

        /// <summary>The object counts run out.</summary>
        ObjectCountsRunOut = 5,

        /// <summary>The page lengths run out.</summary>
        LengthsRunOut = 6,

        /// <summary>The shared counts run out.</summary>
        SharedCountsRunOut = 7,

        /// <summary>The identifiers run out.</summary>
        IdentifiersRunOut = 8,

        /// <summary>The numerators run out.</summary>
        NumeratorsRunOut = 9,

        /// <summary>The content offsets run out.</summary>
        ContentOffsetsRunOut = 10,

        /// <summary>The content lengths run out.</summary>
        ContentLengthsRunOut = 11,

        /// <summary>An identifier when there is no shared table.</summary>
        IdentifierWithoutTable = 12,

        /// <summary>An identifier past the shared table.</summary>
        IdentifierOutOfRange = 13,

        /// <summary>The page table runs into the shared table.</summary>
        PagePastSharedTable = 14,

        /// <summary>More objects than a file may hold.</summary>
        TooManyObjects = 15,

        /// <summary>A first object past the last number.</summary>
        FirstObjectTooHigh = 16,

        /// <summary>A page that runs past the file.</summary>
        PagePastFile = 17,

        /// <summary>A negative group count.</summary>
        NegativeGroups = 18,

        /// <summary>More groups than a file may hold.</summary>
        TooManyGroups = 19,

        /// <summary>A negative first page group count.</summary>
        NegativeFirstPageGroups = 20,

        /// <summary>More first page groups than groups.</summary>
        MoreFirstPageGroups = 21,

        /// <summary>Groups with no length.</summary>
        EmptyGroups = 22,

        /// <summary>More groups than the data has bits.</summary>
        MoreGroupsThanBits = 23,

        /// <summary>No first object number.</summary>
        NoFirstObject = 24,

        /// <summary>A group past the last object number.</summary>
        ObjectPastLast = 25,

        /// <summary>A group at the start of the file.</summary>
        GroupAtStart = 26,

        /// <summary>A group past the end of the file.</summary>
        GroupPastFile = 27,

        /// <summary>A first page group that runs past the first page.</summary>
        GroupPastFirstPage = 28,

        /// <summary>A group naming a free object.</summary>
        FreeObject = 29,

        /// <summary>A group beside its object.</summary>
        MovedObject = 30,

        /// <summary>A group with the wrong object count.</summary>
        WrongObjectCount = 31,

        /// <summary>A shared table offset outside the data.</summary>
        SharedOffsetOutside = 32,

        /// <summary>An outline offset inside the shared table.</summary>
        OutlineInsideSharedTable = 33,

        /// <summary>An outline offset that is zero or negative.</summary>
        OutlineNotPositive = 34,

        /// <summary>An outline offset that is not a number.</summary>
        OutlineNotANumber = 35,

        /// <summary>An outline table past the data.</summary>
        OutlinePastData = 36,

        /// <summary>An outline without a first object.</summary>
        OutlineNoObject = 37,

        /// <summary>An outline without objects.</summary>
        OutlineNoCount = 38,

        /// <summary>An outline past the last object number.</summary>
        OutlineTooManyObjects = 39,

        /// <summary>An outline without length.</summary>
        OutlineNoLength = 40,

        /// <summary>An outline at the start of the file.</summary>
        OutlineAtStart = 41,

        /// <summary>An outline past the end of the file.</summary>
        OutlinePastFile = 42,

        /// <summary>An outline beside its object.</summary>
        OutlineMoved = 43,

        /// <summary>Data cut inside one of its sections.</summary>
        Cut = 44,
    }

    /// <summary>What is wrong with a file's hints.</summary>
    private enum FileFault
    {
        /// <summary>Nothing is wrong.</summary>
        None = 0,

        /// <summary>The file is not linearized.</summary>
        NotLinearized = 1,

        /// <summary>The file names no hint stream.</summary>
        NoHintRange = 2,

        /// <summary>The first hint range points elsewhere.</summary>
        MovedFirst = 3,

        /// <summary>The second hint range points elsewhere.</summary>
        MovedSecond = 4,

        /// <summary>The second stream does not fit the decode budget.</summary>
        OverBudget = 5,

        /// <summary>The hint range points where no object starts.</summary>
        NotAnObject = 6,
    }

    /// <summary>A table of any shape gives the ranges of the file's pages, and the same table with one thing wrong gives none.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void OnlyUndamagedTablesAreAccepted(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Shapes,
            Gen.Const(shape.Pick(Enum.GetValues<HintFault>())),
            Gen.Const(shape.Range(0, HintLab.Sections - 1)),
            Gen.UInt)).Sample(
            (shape, fault, section, random) =>
            {
                // A cut takes its section from the value's remainder, so the remainder is set to each section in turn.
                var value = fault == HintFault.Cut ? (random - (random % HintLab.Sections)) + (uint)section : random;
                using var lab = new HintLab();
                var ranges = lab.Decode(shape, fault, value, cancellationToken);
                if (fault != HintFault.None)
                {
                    return ranges is null;
                }

                var first = new PdfHintPageRange(lab.FirstPageOffset, lab.Info.FirstPageEndOffset - lab.FirstPageOffset, HintLab.FirstPage, HintLab.PageObjects);
                var second = new PdfHintPageRange(lab.Info.FirstPageEndOffset, lab.PageTreeOffset - lab.Info.FirstPageEndOffset, HintLab.SecondPage, HintLab.PageObjects);
                return ranges is not null && ranges.AsSpan().SequenceEqual([first, second]);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>A second hint stream is appended to the first within the decode budget the file was opened with.</summary>
    [Test]
    public void TheSecondStreamStaysWithinTheBudget() =>
        Gen.Select(Gen.Byte[0, LongestPart], Gen.Byte[0, LongestPart]).Sample(static (first, second) =>
        {
            var one = new byte[first + 1];
            var two = new byte[second];
            var total = one.Length + two.Length;
            var enough = PdfOpenContext.Create(new() { MaxDecompressedBytes = total });
            var short1 = PdfOpenContext.Create(new() { MaxDecompressedBytes = Math.Max(1, total - 1) });
            var empty = PdfLinearizationHints.Join(one, [], null);
            var joined = PdfLinearizationHints.Join(one, two, enough);
            var over = PdfLinearizationHints.Join(one, two, short1);
            var unbounded = PdfLinearizationHints.Join(one, two, null);
            return joined?.Length == total && unbounded?.Length == total && (total == 1 || over is null) && ReferenceEquals(empty, one) && (second != 0 || ReferenceEquals(joined, one));
        });

    /// <summary>Both readers give ranges for a file whose hints are all readable, and none otherwise.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task UnreadableHintStreamsGiveNoRanges(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<FileFault>())),
            Gen.Const(shape.Flag()),
            Gen.Int[0, NotHintStreams.Length - 1],
            Gen.Const(shape.Range(1, PageCounts)))).SampleAsync(
            async (fault, overflow, target, pages) =>
            {
                var two = overflow || fault is FileFault.MovedSecond or FileFault.OverBudget;
                var bytes = two ? LinearizedDocuments.CreateWithSecondHint() : LinearizedDocuments.Create(false);
                var options = new PdfOpenOptions();
                if (fault == FileFault.NotLinearized)
                {
                    bytes = TestPdf.Create(pages);
                }
                else if (fault == FileFault.NoHintRange)
                {
                    bytes = WithoutHintRange(bytes);
                }
                else if (fault is FileFault.MovedFirst or FileFault.MovedSecond)
                {
                    bytes = MovedHint(bytes, fault == FileFault.MovedSecond, NotHintStreams[target], 0);
                }
                else if (fault == FileFault.NotAnObject)
                {
                    bytes = MovedHint(bytes, false, NotHintStreams[target], 1);
                }
                else if (fault == FileFault.OverBudget)
                {
                    using var measured = PdfDocumentReader.Open(bytes, null);
                    var hints = PdfDocumentLinearization.GetInfo(measured)!.Hints;
                    options = new() { MaxDecompressedBytes = StreamAt(measured, hints[0].Offset).DecodeToArray(cancellationToken).Length };
                }

                using var document = PdfDocumentReader.OpenWith(bytes, options);
                var ranges = ReadRanges(document, cancellationToken);
                var later = await PdfLinearizationHints.GetPageRangesAsync(document, cancellationToken);
                return (ranges is not null) == (fault == FileFault.None) && (later is not null) == (ranges is not null);
            },
            iter: FileSamples);

    /// <summary>Renames /H, leaving a linearized file that names no hint stream.</summary>
    /// <param name="bytes">A linearized file.</param>
    /// <returns>The changed file.</returns>
    internal static byte[] WithoutHintRange(byte[] bytes)
    {
        var copy = bytes.ToArray();
        var at = Encoding.Latin1.GetString(copy).IndexOf("/H [", StringComparison.Ordinal);
        "/X ["u8.CopyTo(copy.AsSpan(at));
        return copy;
    }

    /// <summary>Reads the stream object at an offset.</summary>
    /// <param name="document">The document.</param>
    /// <param name="offset">The offset.</param>
    /// <returns>The stream.</returns>
    /// <exception cref="InvalidOperationException">No stream starts at the offset.</exception>
    internal static PdfStream StreamAt(PdfDocument document, long offset) =>
        StoreParsing.TryParseObjectAt(document.Objects, offset, out _, out var value) && value.AsStream() is { } stream
            ? stream
            : throw new InvalidOperationException("No hint stream.");

    /// <summary>Reads the ranges with the blocking reader.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The page ranges, or null.</returns>
    private static PdfHintPageRange[]? ReadRanges(PdfDocument document, CancellationToken cancellationToken) =>
        PdfLinearizationHints.GetPageRanges(document, cancellationToken);

    /// <summary>Points one hint range at, or just inside, an object that is not a stream.</summary>
    /// <param name="bytes">A linearized file.</param>
    /// <param name="second">Whether to move the second range.</param>
    /// <param name="number">The object to point at.</param>
    /// <param name="past">The bytes past the object's start.</param>
    /// <returns>The damaged file.</returns>
    private static byte[] MovedHint(byte[] bytes, bool second, int number, int past)
    {
        long offset;
        using (var document = PdfDocumentReader.Open(bytes, null))
        {
            offset = StoreRevisions.GetDefinitionOffset(document.Objects, number) + past;
        }

        var copy = bytes.ToArray();
        var text = Encoding.Latin1.GetString(copy);
        var start = text.IndexOf("/H [", StringComparison.Ordinal) + "/H [".Length;
        var end = text.IndexOf(']', start);
        var numbers = text[start..end].Split(' ');
        numbers[second ? numbers.Length / RangeCount : 0] = offset.ToString("D10", CultureInfo.InvariantCulture);
        _ = Encoding.Latin1.GetBytes(string.Join(' ', numbers), copy.AsSpan(start));
        return copy;
    }

    /// <summary>A linearized file and the tables that describe it.</summary>
    private sealed class HintLab : IDisposable
    {
        /// <summary>The page dictionary of the first page.</summary>
        internal const int FirstPage = 5;

        /// <summary>The page dictionary of the second page.</summary>
        internal const int SecondPage = 1;

        /// <summary>The objects of each page.</summary>
        internal const int PageObjects = 2;

        /// <summary>The sections data can be cut in.</summary>
        internal const int Sections = 6;

        /// <summary>The content of the second page.</summary>
        private const int SecondContent = 2;

        /// <summary>The page tree root, which follows the second page.</summary>
        private const int PageTree = 3;

        /// <summary>The content of the first page.</summary>
        private const int FirstContent = 6;

        /// <summary>The linearization dictionary, which lies before the hint stream.</summary>
        private const int Dictionary = 7;

        /// <summary>The page count of a table whose rows run past the data.</summary>
        private const int ManyPages = 200;

        /// <summary>The number that makes a count negative.</summary>
        private const uint Negative = 0x8000_0000;

        /// <summary>The spread of the random excess over a limit.</summary>
        private const uint Spread = 1000;

        /// <summary>The bytes of the outline table.</summary>
        private const int OutlineBytes = 16;

        /// <summary>The bits of a packed value.</summary>
        private const int ValueBits = sizeof(uint) * 8;

        /// <summary>Each field that has a width, with a way to set it.</summary>
        private static readonly Func<LinearizationHintTable, int, LinearizationHintTable>[] Widths =
        [
            static (table, width) => table with { DeltaObjectBits = width },
            static (table, width) => table with { DeltaPageLengthBits = width },
            static (table, width) => table with { ContentOffsetBits = width, ContentRows = false },
            static (table, width) => table with { ContentLengthBits = width, ContentRows = false },
            static (table, width) => table with { SharedCountBits = width },
            static (table, width) => table with { SharedIdBits = width },
            static (table, width) => table with { NumeratorBits = width },
            static (table, width) => table with { GroupCountBits = width },
            static (table, width) => table with { GroupLengthBits = width },
        ];

        /// <summary>The document.</summary>
        private readonly PdfDocument _document = PdfDocumentReader.Open(LinearizedDocuments.Create(false), null);

        /// <summary>Initializes a new instance of the <see cref="HintLab"/> class.</summary>
        /// <exception cref="InvalidOperationException">The test file is not linearized.</exception>
        internal HintLab() => Info = PdfDocumentLinearization.GetInfo(_document) ?? throw new InvalidOperationException("Not linearized.");

        /// <summary>Gets the linearization header.</summary>
        internal PdfLinearizationInfo Info { get; }

        /// <summary>Gets the offset of the first page.</summary>
        internal long FirstPageOffset => Offset(FirstPage);

        /// <summary>Gets the offset of the page tree.</summary>
        internal long PageTreeOffset => Offset(PageTree);

        /// <summary>Gets the length of the hint object.</summary>
        private uint HintLength => (uint)Info.Hints[0].Length;

        /// <inheritdoc/>
        public void Dispose() => _document.Dispose();

        /// <summary>Builds the table of a shape, damages it and decodes it.</summary>
        /// <param name="shape">The shape.</param>
        /// <param name="fault">What is wrong.</param>
        /// <param name="value">Chooses among the ways of being wrong.</param>
        /// <param name="cancellationToken">Cancels decoding.</param>
        /// <returns>The page ranges, or null.</returns>
        internal PdfHintPageRange[]? Decode(HintShape shape, HintFault fault, uint value, CancellationToken cancellationToken)
        {
            var table = Damage(Valid(Fitted(shape, fault)), fault, value);
            var written = table.Write();
            var dictionary = new PdfDictionary(_document.Objects);
            dictionary.Set(KnownName.S, PdfValue.FromInteger(SharedOffset(written, fault, value)));
            if (table.Outline is not null)
            {
                dictionary.Set(KnownName.O, OutlineOffset(written, fault, value));
            }

            var length = fault == HintFault.Cut ? CutLength(written, value) : written.Data.Length;
            var data = written.Data.AsSpan(0, length);
            var info = Info with
            {
                PageCount = PageCount(fault),
                FirstPageObjectNumber = fault == HintFault.FirstObjectTooHigh ? PdfLimits.MaxObjectNumber - (int)(value % PageObjects) : FirstPage,
            };
            return PdfLinearizationHints.Decode(_document, info, new(dictionary, data.ToArray()), data, cancellationToken);
        }

        /// <summary>Gives a shape the parts a fault needs to have something to damage.</summary>
        /// <param name="shape">The shape.</param>
        /// <param name="fault">What is wrong.</param>
        /// <returns>The shape with the needed parts.</returns>
        private static HintShape Fitted(HintShape shape, HintFault fault)
        {
            var needsGroups = fault is >= HintFault.EmptyGroups and <= HintFault.WrongObjectCount or HintFault.NumeratorsRunOut or HintFault.Cut;
            var needsOutline = fault is >= HintFault.OutlineInsideSharedTable and < HintFault.Cut;
            return shape with { Grouped = shape.Grouped || needsGroups, Outline = needsOutline && shape.Outline == 0 ? 1 : shape.Outline };
        }

        /// <summary>Gets the page count given to the reader: many when a run of rows must outlast the data.</summary>
        /// <param name="fault">What is wrong.</param>
        /// <returns>The number of pages.</returns>
        private static int PageCount(HintFault fault) =>
            fault is HintFault.ObjectCountsRunOut or HintFault.LengthsRunOut or HintFault.SharedCountsRunOut
                or HintFault.ContentOffsetsRunOut or HintFault.ContentLengthsRunOut
                ? ManyPages
                : PageObjects;

        /// <summary>Makes one width too wide.</summary>
        /// <param name="table">The valid table.</param>
        /// <param name="value">Chooses the field and the width.</param>
        /// <returns>The table.</returns>
        private static LinearizationHintTable Widen(LinearizationHintTable table, uint value) =>
            Widths[(int)(value % (uint)Widths.Length)](table, Wide + 1 + (int)(value / (uint)Widths.Length % Spread));

        /// <summary>Gets the bits a value needs.</summary>
        /// <param name="largest">The value.</param>
        /// <returns>The bit count.</returns>
        private static int Needed(uint largest) => ValueBits - BitOperations.LeadingZeroCount(largest);

        /// <summary>Cuts inside one section of the data.</summary>
        /// <param name="written">The data.</param>
        /// <param name="value">Chooses the section and the byte.</param>
        /// <returns>The length to keep.</returns>
        private static int CutLength(LinearizationHintTable.Written written, uint value)
        {
            var section = (int)(value % Sections);
            int[] bounds = [0, written.SharedOffset, .. written.SectionEnds];
            return bounds[section] + (int)(value / Sections % (uint)(bounds[section + 1] - bounds[section]));
        }

        /// <summary>Gets the /S value.</summary>
        /// <param name="written">The data.</param>
        /// <param name="fault">What is wrong.</param>
        /// <param name="value">Chooses the wrong offset.</param>
        /// <returns>The offset.</returns>
        private static long SharedOffset(LinearizationHintTable.Written written, HintFault fault, uint value)
        {
            if (fault != HintFault.SharedOffsetOutside)
            {
                return written.SharedOffset;
            }

            // Either inside the page header, or too near the end for a shared header.
            var header = written.SectionEnds[0] - written.SharedOffset;
            return value % PageObjects == 0 ? value % (uint)written.SharedOffset % header : written.Data.Length - header + 1 + (value % Spread);
        }

        /// <summary>Gets the /O value.</summary>
        /// <param name="written">The data.</param>
        /// <param name="fault">What is wrong.</param>
        /// <param name="value">Chooses the wrong offset.</param>
        /// <returns>The value.</returns>
        private static PdfValue OutlineOffset(LinearizationHintTable.Written written, HintFault fault, uint value) => fault switch
        {
            HintFault.OutlineInsideSharedTable => PdfValue.FromInteger(1 + (value % (uint)written.SharedOffset)),
            HintFault.OutlineNotPositive => PdfValue.FromInteger(-(long)(value % Spread)),
            HintFault.OutlineNotANumber => PdfValue.FromBoolean(value % PageObjects == 0),
            HintFault.OutlinePastData => PdfValue.FromInteger(written.Data.Length - OutlineBytes + 1 + (value % Spread)),
            _ => PdfValue.FromInteger(written.OutlineOffset),
        };

        /// <summary>Gets an object's file offset.</summary>
        /// <param name="number">The object number.</param>
        /// <returns>The offset.</returns>
        private long Offset(int number) => StoreRevisions.GetDefinitionOffset(_document.Objects, number);

        /// <summary>Makes a table that describes the file in the given shape.</summary>
        /// <param name="shape">The shape.</param>
        /// <returns>The table.</returns>
        private LinearizationHintTable Valid(HintShape shape)
        {
            var end = (uint)Info.FirstPageEndOffset;
            var first = (uint)Offset(FirstPage);
            uint[] pageLengths = [end - first, (uint)Offset(PageTree) - end];
            var leastPage = 1 + (shape.Least % Math.Min(pageLengths[0], pageLengths[1]));
            uint[] groups =
            [
                (uint)(Offset(FirstContent) - Offset(FirstPage)), (uint)(end - Offset(FirstContent)), (uint)(Offset(SecondContent) - Offset(SecondPage)),
                (uint)(Offset(PageTree) - Offset(SecondContent)),
            ];
            var leastGroup = 1 + (shape.Least % groups.Min());
            uint[] counts = shape.Grouped ? [shape.FirstShared, shape.SecondShared] : [0, 0];
            var idBits = shape.IdBits is > 0 and < IdentifierBits ? IdentifierBits : shape.IdBits;
            var identifiers = Enumerable.Range(0, (int)(counts[0] + counts[1])).Select(i => idBits == 0 ? 0U : (shape.Least + (uint)i) % Groups).ToArray();
            var table = new LinearizationHintTable
            {
                LeastObjects = PageObjects,
                FirstObjectLocation = first - HintLength,
                DeltaObjectBits = shape.ObjectBits,
                LeastPageLength = leastPage,
                DeltaPageLengthBits = Math.Max(shape.LengthBits, Needed(pageLengths.Max() - leastPage)),
                ObjectDeltas = [0, 0],
                LengthDeltas = [pageLengths[0] - leastPage, pageLengths[1] - leastPage],
                SharedCountBits = Math.Max(shape.CountBits, Needed(counts.Max())),
                SharedCounts = counts,
                SharedIdBits = idBits,
                Identifiers = identifiers,
                NumeratorBits = shape.NumeratorBits,
                ContentOffsetBits = shape.ContentOffsetBits,
                ContentLengthBits = shape.ContentLengthBits,
                FirstObjectNumber = SecondPage,
                FirstObjectOffset = (uint)Offset(SecondPage) - HintLength,
                GroupCountBits = shape.GroupCountBits,
                LeastGroupLength = leastGroup,
                GroupLengthBits = Math.Max(shape.GroupLengthBits, Needed(groups.Max() - leastGroup)),
                Outline = shape.Outline switch
                {
                    0 => null,
                    1 => [SecondPage, (uint)Offset(SecondPage) - HintLength, 1, shape.OutlineLength],
                    _ => [Dictionary, (uint)Offset(Dictionary), 1, shape.OutlineLength],
                },
            };
            return shape.Grouped
                ? table with
                {
                    FirstPageObjects = PageObjects,
                    TotalObjects = Groups,
                    GroupDeltas = [.. groups.Select(length => length - leastGroup)],
                    Signed = shape.Signed,
                    GroupCounts = [0, 0, 0, 0],
                }
                : table;
        }

        /// <summary>Makes one thing wrong with a table.</summary>
        /// <param name="table">The valid table.</param>
        /// <param name="fault">What to make wrong.</param>
        /// <param name="value">Chooses among the ways of being wrong.</param>
        /// <returns>The table.</returns>
        private LinearizationHintTable Damage(LinearizationHintTable table, HintFault fault, uint value) => fault switch
        {
            < HintFault.NegativeGroups => DamagePages(table, fault, value),
            < HintFault.OutlineNoObject => DamageGroups(table, fault, value),
            < HintFault.Cut => DamageOutline(table, fault, value),
            _ => table with { GroupLengthBits = Wide, GroupCountBits = 1 + (int)(value % Wide), Signed = [true, table.Signed[1], table.Signed[2], table.Signed[3]] },
        };

        /// <summary>Makes one thing wrong with the page offset table.</summary>
        /// <param name="table">The valid table.</param>
        /// <param name="fault">What to make wrong.</param>
        /// <param name="value">Chooses among the ways of being wrong.</param>
        /// <returns>The table.</returns>
        private LinearizationHintTable DamagePages(LinearizationHintTable table, HintFault fault, uint value)
        {
            var width = 1 + (int)(value % Wide);
            var empty = table with { DeltaObjectBits = 0, DeltaPageLengthBits = 0, SharedCountBits = 0, ContentOffsetBits = 0, ContentLengthBits = 0, LeastPageLength = 1, ContentRows = false };
            return fault switch
            {
                HintFault.NoObjects => table with { LeastObjects = 0 },
                HintFault.NoFirstLocation => table with { FirstObjectLocation = 0 },
                HintFault.NoPageLength => table with { LeastPageLength = 0 },
                HintFault.WideField => Widen(table, value),
                HintFault.ObjectCountsRunOut => table with { DeltaObjectBits = Wide, ObjectDeltas = [] },
                HintFault.LengthsRunOut => empty with { DeltaPageLengthBits = Wide, ObjectDeltas = [], LengthDeltas = [] },
                HintFault.SharedCountsRunOut => empty with { SharedCountBits = Wide, ObjectDeltas = [], LengthDeltas = [], SharedCounts = [] },
                HintFault.IdentifiersRunOut => table with { SharedCountBits = Wide, SharedCounts = [uint.MaxValue, 0], SharedIdBits = width, Identifiers = [] },
                HintFault.NumeratorsRunOut => table with { SharedCountBits = Wide, SharedCounts = [uint.MaxValue, 0], SharedIdBits = 0, Identifiers = [], NumeratorBits = width },
                HintFault.ContentOffsetsRunOut => empty with { ContentOffsetBits = Wide, SharedCounts = [] },
                HintFault.ContentLengthsRunOut => empty with { ContentLengthBits = Wide, SharedCounts = [] },
                HintFault.IdentifierWithoutTable => table with
                {
                    FirstPageObjects = 0, TotalObjects = 0, GroupDeltas = [], Signed = [], GroupCounts = [],
                    SharedCountBits = Wide, SharedCounts = [1 + (value % Spread), 0], SharedIdBits = 0, Identifiers = [],
                },
                HintFault.IdentifierOutOfRange => table with { SharedCountBits = Wide, SharedCounts = [1, 0], SharedIdBits = Wide, Identifiers = [table.TotalObjects + (value % Spread)] },
                HintFault.PagePastSharedTable => table with { ContentLengthBits = Wide, ContentRows = false },
                HintFault.TooManyObjects => table with { LeastObjects = (uint)PdfLimits.MaxObjectNumber + 1 + (value % Spread) },
                HintFault.PagePastFile => table with { LeastPageLength = (uint)Info.FileLength + (value % Spread) },
                _ => table,
            };
        }

        /// <summary>Makes one thing wrong with the shared object table.</summary>
        /// <param name="table">The valid table.</param>
        /// <param name="fault">What to make wrong.</param>
        /// <param name="value">Chooses among the ways of being wrong.</param>
        /// <returns>The table.</returns>
        private LinearizationHintTable DamageGroups(LinearizationHintTable table, HintFault fault, uint value)
        {
            var excess = 1 + (value % Spread);
            return fault switch
            {
                HintFault.NegativeGroups => table with { TotalObjects = Negative | value },
                HintFault.TooManyGroups => table with { TotalObjects = (uint)PdfLimits.MaxObjectNumber + excess },
                HintFault.NegativeFirstPageGroups => table with { FirstPageObjects = Negative | value },
                HintFault.MoreFirstPageGroups => table with { FirstPageObjects = table.TotalObjects + excess },
                HintFault.EmptyGroups => table with { LeastGroupLength = 0 },
                HintFault.MoreGroupsThanBits => table with { TotalObjects = PdfLimits.MaxObjectNumber },
                HintFault.NoFirstObject => table with { FirstObjectNumber = 0 },
                HintFault.ObjectPastLast => table with { FirstObjectNumber = (uint)PdfLimits.MaxObjectNumber + (value % PageObjects) },
                HintFault.GroupAtStart => table with { FirstObjectOffset = 0 },
                HintFault.GroupPastFile => table with { FirstObjectOffset = (uint)Info.FileLength + excess },
                HintFault.GroupPastFirstPage => table with { GroupLengthBits = Wide, GroupDeltas = [table.GroupDeltas[0], table.GroupDeltas[1] + excess, table.GroupDeltas[2], table.GroupDeltas[3]] },
                HintFault.FreeObject => table with { FirstObjectNumber = ManyPages + excess },
                HintFault.MovedObject => table with { FirstObjectOffset = table.FirstObjectOffset + 1 + (value % PageObjects) },
                HintFault.WrongObjectCount => table with { GroupCountBits = Wide, GroupCounts = [excess, 0, 0, 0] },
                _ => table,
            };
        }

        /// <summary>Makes one thing wrong with the outline table's four fields.</summary>
        /// <param name="table">The valid table.</param>
        /// <param name="fault">What to make wrong.</param>
        /// <param name="value">Chooses among the ways of being wrong.</param>
        /// <returns>The table.</returns>
        private LinearizationHintTable DamageOutline(LinearizationHintTable table, HintFault fault, uint value)
        {
            var fields = table.Outline!;
            var (number, offset, count, length) = (fields[0], fields[1], fields[2], fields[3]);
            return table with
            {
                Outline = fault switch
                {
                    HintFault.OutlineNoObject => [0, offset, count, length],
                    HintFault.OutlineNoCount => [number, offset, 0, length],
                    HintFault.OutlineTooManyObjects => [number, offset, uint.MaxValue - (value % Spread), length],
                    HintFault.OutlineNoLength => [number, offset, count, 0],
                    HintFault.OutlineAtStart => [number, 0, count, length],
                    HintFault.OutlinePastFile => [number, (uint)Info.FileLength + (value % Spread), count, length],
                    HintFault.OutlineMoved => [number, offset + 1 + (value % PageObjects), count, length],
                    _ => fields,
                },
            };
        }
    }

    /// <summary>The choices that shape a valid table.</summary>
    /// <param name="ObjectBits">The width of the object count deltas.</param>
    /// <param name="LengthBits">The width of the page length deltas, raised to what they need.</param>
    /// <param name="CountBits">The width of the shared counts, raised to what they need.</param>
    /// <param name="IdBits">The width of the shared identifiers.</param>
    /// <param name="NumeratorBits">The width of the numerators.</param>
    /// <param name="ContentOffsetBits">The width of the content offsets.</param>
    /// <param name="ContentLengthBits">The width of the content lengths.</param>
    /// <param name="GroupCountBits">The width of the group object counts.</param>
    /// <param name="GroupLengthBits">The width of the group lengths, raised to what they need.</param>
    /// <param name="FirstShared">The shared references of the first page.</param>
    /// <param name="SecondShared">The shared references of the second page.</param>
    /// <param name="Signed">Which groups have signatures.</param>
    /// <param name="Grouped">Whether the table has shared groups.</param>
    /// <param name="Outline">No outline, one after the hints or one before them.</param>
    /// <param name="Least">Chooses the least page and group lengths.</param>
    /// <param name="OutlineLength">The outline group length.</param>
    private sealed record HintShape(
        int ObjectBits,
        int LengthBits,
        int CountBits,
        int IdBits,
        int NumeratorBits,
        int ContentOffsetBits,
        int ContentLengthBits,
        int GroupCountBits,
        int GroupLengthBits,
        uint FirstShared,
        uint SecondShared,
        bool[] Signed,
        bool Grouped,
        int Outline,
        uint Least,
        uint OutlineLength);
}
