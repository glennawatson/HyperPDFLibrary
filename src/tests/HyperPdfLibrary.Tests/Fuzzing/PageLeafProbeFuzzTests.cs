// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when a page can wait for a full parse without losing an immediate read or a diagnostic.</summary>
public sealed class PageLeafProbeFuzzTests
{
    /// <summary>A dictionary outside the page tree so opening the file does not read it first.</summary>
    private const int Candidate = 4;

    /// <summary>The largest box corner generated, either side of zero.</summary>
    private const int Extent = 50;

    /// <summary>The corners of a box.</summary>
    private const int Corners = 4;

    /// <summary>The index of a box's right edge.</summary>
    private const int Right = 2;

    /// <summary>The index of a box's top edge.</summary>
    private const int Top = 3;

    /// <summary>The most entries or items generated.</summary>
    private const int MostItems = 3;

    /// <summary>How deep generated values nest.</summary>
    private const int ValueDepth = 3;

    /// <summary>The number of values tried.</summary>
    private const int Samples = 1000;

    /// <summary>The nearest and furthest the padding stops short of the first window, either side of the point where endobj just fits.</summary>
    private const int NearestShortfall = 20;

    /// <summary>The furthest the padding stops short of the first window.</summary>
    private const int FurthestShortfall = 40;

    /// <summary>A value of a kind the probe steps over.</summary>
    private static readonly Gen<string> Leaves = Gen.OneOf(
        Gen.Int[-Extent, Extent].Select(static number => number.ToString(CultureInfo.InvariantCulture)),
        Gen.Int[1, Extent].Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")),
        Gen.Int[1, Extent].Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number}.5")),
        Gen.Char['a', 'z'].Array[1, MostItems].Select(static letters => $"/{new string(letters)}"),
        Gen.Char['a', 'z'].Array[0, MostItems].Select(static letters => $"({new string(letters)})"),
        Gen.Byte.Select(static value => string.Create(CultureInfo.InvariantCulture, $"<{value:X2}>")),
        Gen.OneOf(Gen.Const("true"), Gen.Const("false"), Gen.Const("null")));

    /// <summary>A well formed value, nested in arrays and dictionaries.</summary>
    private static readonly Gen<string> Values = Nested(ValueDepth);

    /// <summary>A token that makes a value unreadable wherever it stands.</summary>
    private static readonly Gen<string> Breakers = Gen.OneOf(Gen.Const("obj"), Gen.Const("{"), Gen.Const("endstream"), Gen.Const("+"), Gen.Const("-."));

    /// <summary>Entries the probe reads, and last one it steps over.</summary>
    private static readonly string[] PageEntries =
    [
        "/MediaBox [0 0 1 1]", "/CropBox [0 0 1 1]", "/Resources 5 0 R", "/Rotate 5 0 R", "/UserUnit 5 0 R", "/Extra 1",
    ];

    /// <summary>How a value is damaged.</summary>
    private enum Damage
    {
        /// <summary>Not at all.</summary>
        None = 0,

        /// <summary>A token that is no value, between two values.</summary>
        Broken = 1,

        /// <summary>An array closed as a dictionary.</summary>
        Mismatched = 2,

        /// <summary>Only the token that is no value.</summary>
        Bare = 3,
    }

    /// <summary>A dictionary counts only when a whole endobj follows it inside the first window.</summary>
    [Test]
    public void TheDictionaryMustCloseWithEndObj() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("closed", "number", "keyword", "long")),
            Gen.Const(shape.Range(NearestShortfall, FurthestShortfall)))).Sample(static (tail, shortfall) =>
        {
            var body = tail switch
            {
                "closed" => "<< /Extra 1 >>",
                "number" => string.Create(CultureInfo.InvariantCulture, $"<< /Extra 1 >> {shortfall}"),
                "keyword" => "<< /Extra 1 >> stream",
                _ => $"<< /Extra ({new string('a', StoreParsing.InitialWindow - shortfall)}) >>",
            };

            // Padding this much shorter than the window leaves endobj ending exactly at the window's end. A stream is
            // read a window at a time, where an array in memory is not.
            var fits = shortfall > "4 0 obj\n<< /Extra () >>\nendobj".Length;
            using var file = new MemoryStream(StructureDocuments.Build(string.Empty, string.Empty, body, "1"));
            using var doc = PdfDocumentReader.Open(file, null);
            return PageLeafProbe.TryRead(doc.Objects, new(Candidate, 0)) == (tail == "closed" || (tail == "long" && fits));
        });

    /// <summary>A box is taken only as four numbers, ordered and with an area.</summary>
    [Test]
    public void BoxesAreTakenOnlyWhenUsable() =>
        Gen.Select(Gen.Int[-Extent, Extent].Array[Corners - 1, Corners + 1], Gen.Bool, Gen.Bool).Sample(
            static (numbers, crop, broken) =>
            {
                var text = string.Join(' ', numbers.Select(static number => number.ToString(CultureInfo.InvariantCulture)));
                var box = broken ? $"[{text} +]" : $"[{text}]";
                var expected = !broken && numbers.Length == Corners && numbers[0] < numbers[Right] && numbers[1] < numbers[Top];
                return Accepts($"/{(crop ? "CropBox" : "MediaBox")} {box}", expected);
            },
            iter: Samples);

    /// <summary>A key the probe reads that appears twice, or a box written elsewhere, is left to the full parse.</summary>
    [Test]
    public void RepeatedKeysFallBackToParsing() =>
        Gen.Int[0, PageEntries.Length - 1].Array[0, MostItems].Sample(
            static keys =>
            {
                var entries = string.Join(' ', keys.Select(static key => PageEntries[key]));
                var read = keys.Where(static key => key < PageEntries.Length - 1).ToList();
                return Accepts(entries, read.Count == read.Distinct().Count()) && Accepts("/MediaBox 5 0 R", false);
            },
            iter: Samples);

    /// <summary>Any well formed value is stepped over; one with a broken token or a mismatched bracket is not.</summary>
    [Test]
    public void AnyValueIsSkippedUnlessBroken() =>
        Gen.Select(Values, Values, Breakers, Gen.Enum<Damage>()).Sample(
            static (before, after, breaker, damage) =>
            {
                var value = damage switch
                {
                    Damage.None => $"[{before} {after}]",
                    Damage.Broken => $"[{before} {breaker} {after}]",
                    Damage.Mismatched => $"[{before} {after} >>",
                    _ => breaker,
                };
                return Accepts($"/Resources 5 0 R /Extra {value}", damage == Damage.None);
            },
            iter: Samples);

    /// <summary>Nesting is stepped over up to the limit and left to the full parse beyond it.</summary>
    [Test]
    public void NestingIsSkippedToTheLimit() =>
        Gen.Select(Gen.Int[1, PdfLimits.MaxNesting + MostItems], Gen.Bool).Sample(
            static (depth, dictionary) =>
            {
                var open = string.Concat(Enumerable.Repeat(dictionary ? "<< /K " : "[", depth));
                var close = string.Concat(Enumerable.Repeat(dictionary ? " >>" : "]", depth));
                return Accepts($"/Extra {open}0{close}", depth < PdfLimits.MaxNesting);
            },
            iter: Samples);

    /// <summary>Cross-reference offsets outside the source do not read data, including negative offsets.</summary>
    [Test]
    public void OffsetsMustNameBytesInTheFile() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (amount, above) =>
        {
            using var doc = StructureDocuments.Open(string.Empty, "<< >>");
            var store = doc.Objects;
            store.XrefState.Set(Candidate, XrefEntryType.InFile, above ? store.Source.Length + amount : -1L - amount, 0);
            return !PageLeafProbe.TryRead(store, new(Candidate, 0));
        });

    /// <summary>An offset must name the dictionary of the very object asked for.</summary>
    [Test]
    public void OffsetsMustNameTheObjectsDictionary() =>
        Gen.Byte.Sample(static value =>
        {
            using var list = StructureDocuments.Open(string.Empty, string.Create(CultureInfo.InvariantCulture, $"[{value}]"));
            using var doc = StructureDocuments.Open(string.Empty, "<< >>");
            var store = doc.Objects;
            var other = store.XrefState.GetLocation(1);
            store.XrefState.Set(Candidate, XrefEntryType.InFile, other, 0);
            var mismatched = PageLeafProbe.TryRead(store, new(Candidate, 0));
            store.XrefState.Set(Candidate, XrefEntryType.InFile, 0, 0);
            return !mismatched && !PageLeafProbe.TryRead(store, new(Candidate, 0)) && !PageLeafProbe.TryRead(list.Objects, new(Candidate, 0));
        });

    /// <summary>Generates a well formed value nested no deeper than asked.</summary>
    /// <param name="depth">The levels left.</param>
    /// <returns>The generator.</returns>
    private static Gen<string> Nested(int depth) => depth == 0
        ? Leaves
        : Gen.OneOf(
            Leaves,
            Nested(depth - 1).Array[0, MostItems].Select(static items => $"[{string.Join(' ', items)}]"),
            Nested(depth - 1).Array[0, MostItems].Select(static items => $"<< {string.Join(' ', items.Select(static (item, i) => string.Create(CultureInfo.InvariantCulture, $"/K{i} {item}")))} >>"));

    /// <summary>Tests an unloaded dictionary and, when accepted, checks the eagerly followed reference.</summary>
    /// <param name="entries">The dictionary entries.</param>
    /// <param name="expected">Whether the probe is sufficient.</param>
    /// <returns>Whether the probe's decision and cache agree.</returns>
    private static bool Accepts(string entries, bool expected)
    {
        using var doc = StructureDocuments.Open(string.Empty, $"<< {entries} >>", "1");
        var follows = entries.Contains("/Resources 5 0 R", StringComparison.Ordinal) || entries.Contains("/Rotate 5 0 R", StringComparison.Ordinal)
            || entries.Contains("/UserUnit 5 0 R", StringComparison.Ordinal);
        return PageLeafProbe.TryRead(doc.Objects, new(Candidate, 0)) == expected && (doc.Objects.CacheState[Candidate + 1] is not null) == (expected && follows);
    }
}
