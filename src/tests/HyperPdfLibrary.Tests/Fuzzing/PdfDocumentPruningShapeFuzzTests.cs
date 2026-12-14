// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Deletes pages from files with generated outlines and named destinations, and checks what is pruned.</summary>
public sealed class PdfDocumentPruningShapeFuzzTests
{
    /// <summary>The most pages generated; one is always kept.</summary>
    private const int MostPages = 4;

    /// <summary>The most outline entries and names generated.</summary>
    private const int MostEntries = 6;

    /// <summary>The object number of the first page.</summary>
    private const int FirstPage = 3;

    /// <summary>Where the second leaf is, from the named destinations object.</summary>
    private const int SecondLeaf = 2;

    /// <summary>Where the number object is, from the named destinations object.</summary>
    private const int NumberAt = 3;

    /// <summary>The number of files tried.</summary>
    private const int Samples = 1500;

    /// <summary>An outline entry: its parent among the earlier ones, its page and how it names it.</summary>
    private static readonly Gen<Entry> Entries = Gen.Select(
        Gen.Int[0, MostEntries],
        Gen.Int[0, MostPages - 1],
        Gen.Enum<Naming>(),
        Gen.Bool,
        static (parent, page, naming, open) => new Entry(parent, page, naming, open));

    /// <summary>A whole file.</summary>
    private static readonly Gen<Shape> Shapes = Gen.Select(
        Gen.Select(Gen.Int[2, MostPages], Entries.Array[0, MostEntries], Gen.Enum<RootParent>()),
        Gen.Select(Gen.Int[0, MostPages - 1].Array[0, MostEntries], Gen.Enum<DestsPlace>(), Gen.Int[0, MostEntries]),
        Gen.Select(Gen.Bool.Array[MostPages], Gen.Bool),
        static (outline, names, deletion) => new Shape(
            outline.Item1,
            outline.Item2,
            outline.Item3,
            names.Item1,
            names.Item2,
            names.Item3,
            deletion.Item1,
            deletion.Item2));

    /// <summary>How an outline entry names its page.</summary>
    private enum Naming
    {
        /// <summary>A destination of its own.</summary>
        Destination = 0,

        /// <summary>A go-to action.</summary>
        Action = 1,

        /// <summary>A named destination.</summary>
        Name = 2,

        /// <summary>No destination.</summary>
        None = 3,
    }

    /// <summary>What the outline root's parent entry holds.</summary>
    private enum RootParent
    {
        /// <summary>No parent.</summary>
        Absent = 0,

        /// <summary>A number object, which no count can be kept on.</summary>
        NotADictionary = 1,
    }

    /// <summary>Where the named destinations are.</summary>
    private enum DestsPlace
    {
        /// <summary>A name tree of one leaf.</summary>
        Leaf = 0,

        /// <summary>A name tree of two leaves under a root that also lists itself.</summary>
        Kids = 1,

        /// <summary>The catalog's own dictionary, written in place.</summary>
        InCatalog = 2,

        /// <summary>The catalog's dictionary as its own object.</summary>
        OwnObject = 3,
    }

    /// <summary>
    /// After pages are deleted, no outline entry or name leads to one, entries with children stay without a destination,
    /// childless entries go and the open counts are those of what is left.
    /// </summary>
    [Test]
    public void DeletedPagesArePrunedFromOutlinesAndNames() =>
        Shapes.Sample(
            static shape =>
            {
                var deleted = Enumerable.Range(0, shape.Pages).Where(page => shape.Deletion[page]).Skip(shape.KeepFirst ? 1 : 0).ToArray();
                if (deleted.Length == shape.Pages)
                {
                    deleted = deleted[1..];
                }

                if (deleted.Length == 0)
                {
                    return true;
                }

                using var document = PdfDocumentReader.Open(Build(shape), null);
                PdfDocumentPageOperations.DeletePages(document, deleted);
                return document.PageCount == shape.Pages - deleted.Length && OutlineMatches(document, shape, deleted) && NamesMatch(document, shape, deleted);
            },
            iter: Samples);

    /// <summary>Gets the parent of an entry: an earlier entry, or the root.</summary>
    /// <param name="shape">The file.</param>
    /// <param name="index">The entry.</param>
    /// <returns>The parent's index, or -1 for the root.</returns>
    private static int Parent(Shape shape, int index) => (shape.Entries[index].Parent % (index + 1)) - 1;

    /// <summary>Gets the page an entry leads to, or -1.</summary>
    /// <param name="shape">The file.</param>
    /// <param name="index">The entry.</param>
    /// <returns>The page.</returns>
    private static int Target(Shape shape, int index)
    {
        var entry = shape.Entries[index];
        return entry.Naming switch
        {
            Naming.None => -1,
            Naming.Name => shape.Names.Length == 0 ? -1 : shape.Names[entry.Page % shape.Names.Length] % shape.Pages,
            _ => entry.Page % shape.Pages,
        };
    }

    /// <summary>Determines whether an entry has a child in the generated file.</summary>
    /// <param name="shape">The file.</param>
    /// <param name="index">The entry.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    private static bool HasChild(Shape shape, int index) => Enumerable.Range(0, shape.Entries.Length).Any(child => Parent(shape, child) == index);

    /// <summary>Counts the entries shown under a parent when it is open.</summary>
    /// <param name="shape">The file.</param>
    /// <param name="parent">The parent, or -1 for the root.</param>
    /// <param name="kept">Which entries remain.</param>
    /// <returns>The count.</returns>
    private static int Visible(Shape shape, int parent, Func<int, bool> kept)
    {
        var count = 0;
        for (var child = 0; child < shape.Entries.Length; child++)
        {
            if (Parent(shape, child) != parent || !kept(child))
            {
                continue;
            }

            count += 1 + (shape.Entries[child].Open ? Visible(shape, child, kept) : 0);
        }

        return count;
    }

    /// <summary>Checks the outline that is left against the one that should be.</summary>
    /// <param name="document">The document after deletion.</param>
    /// <param name="shape">The file.</param>
    /// <param name="deleted">The deleted pages.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    private static bool OutlineMatches(PdfDocument document, Shape shape, int[] deleted)
    {
        bool Kept(int index) => HasChild(shape, index) || !deleted.Contains(Target(shape, index));
        var expected = Enumerable.Range(0, shape.Entries.Length).Where(Kept).ToList();
        var root = document.Catalog.GetDictionary(KnownName.Outlines)!;
        var found = new List<int>();
        var pending = new Stack<PdfDictionary>();
        if (root.GetDictionary(KnownName.First) is { } first)
        {
            pending.Push(first);
        }

        while (pending.TryPop(out var entry))
        {
            var index = int.Parse(entry.GetText(KnownName.Title)!, CultureInfo.InvariantCulture);
            found.Add(index);
            if (!EntryMatches(entry, shape, index, deleted, Kept))
            {
                return false;
            }

            PushLinked(pending, entry, KnownName.First);
            PushLinked(pending, entry, KnownName.Next);
        }

        return found.Order().SequenceEqual(expected) && root.GetInt32(KnownName.Count) == Visible(shape, -1, Kept);
    }

    /// <summary>Checks one entry's destination and count.</summary>
    /// <param name="entry">The entry now.</param>
    /// <param name="shape">The file.</param>
    /// <param name="index">Its index.</param>
    /// <param name="deleted">The deleted pages.</param>
    /// <param name="kept">Which entries remain.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    private static bool EntryMatches(PdfDictionary entry, Shape shape, int index, int[] deleted, Func<int, bool> kept)
    {
        var dead = deleted.Contains(Target(shape, index));
        var named = entry.ContainsKey(KnownName.Dest) || entry.ContainsKey(KnownName.A);
        var count = HasChild(shape, index) ? Visible(shape, index, kept) * (shape.Entries[index].Open ? 1 : -1) : 0;
        return named == (!dead && shape.Entries[index].Naming != Naming.None) && entry.GetInt32(KnownName.Count) == count;
    }

    /// <summary>Queues the entry a link names.</summary>
    /// <param name="pending">The queue.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="key">The link.</param>
    private static void PushLinked(Stack<PdfDictionary> pending, PdfDictionary entry, KnownName key)
    {
        if (entry.GetDictionary(key) is { } linked)
        {
            pending.Push(linked);
        }
    }

    /// <summary>Checks that exactly the names of kept pages are left.</summary>
    /// <param name="document">The document after deletion.</param>
    /// <param name="shape">The file.</param>
    /// <param name="deleted">The deleted pages.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    private static bool NamesMatch(PdfDocument document, Shape shape, int[] deleted)
    {
        var expected = Enumerable.Range(0, shape.Names.Length)
            .Where(name => !deleted.Contains(shape.Names[name] % shape.Pages))
            .Select(static name => string.Create(CultureInfo.InvariantCulture, $"n{name}"));
        var found = Listed(document, shape.Place);
        return found.Order(StringComparer.Ordinal).SequenceEqual(expected.Order(StringComparer.Ordinal));
    }

    /// <summary>Lists the names left, from the tree or from the catalog dictionary.</summary>
    /// <param name="document">The document.</param>
    /// <param name="place">Where the names are.</param>
    /// <returns>The names.</returns>
    private static IEnumerable<string> Listed(PdfDocument document, DestsPlace place)
    {
        if (place is DestsPlace.Leaf or DestsPlace.Kids)
        {
            return PdfDocumentNamedDestinations.GetNamedDestinations(document).Select(static item => item.Name);
        }

        var dests = document.Catalog.GetDictionary(KnownName.Dests)!;
        return Enumerable.Range(0, dests.Count).Select(i => Encoding.ASCII.GetString(document.Objects.Names.GetSpelling(dests.GetKeyAt(i))));
    }

    /// <summary>Writes a page reference destination.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The array.</returns>
    private static string Destination(int page) => string.Create(CultureInfo.InvariantCulture, $"[{FirstPage + page} 0 R /Fit]");

    /// <summary>Writes an entry's body.</summary>
    /// <param name="shape">The file.</param>
    /// <param name="index">The entry.</param>
    /// <param name="first">The object number of the first entry.</param>
    /// <returns>The body.</returns>
    private static string Write(Shape shape, int index, int first)
    {
        var parent = Parent(shape, index);
        var siblings = Enumerable.Range(0, shape.Entries.Length).Where(other => Parent(shape, other) == parent).ToList();
        var children = Enumerable.Range(0, shape.Entries.Length).Where(child => Parent(shape, child) == index).ToList();
        var at = siblings.IndexOf(index);
        var entry = shape.Entries[index];
        var naming = entry.Naming switch
        {
            Naming.Destination => $" /Dest {Destination(entry.Page % shape.Pages)}",
            Naming.Action => $" /A << /S /GoTo /D {Destination(entry.Page % shape.Pages)} >>",
            Naming.Name when shape.Names.Length > 0 => string.Create(CultureInfo.InvariantCulture, $" /Dest (n{entry.Page % shape.Names.Length})"),
            Naming.Name => " /Dest (nowhere)",
            _ => string.Empty,
        };
        var links = string.Create(CultureInfo.InvariantCulture, $" /Parent {(parent < 0 ? first - 1 : first + parent)} 0 R");
        links += at > 0 ? string.Create(CultureInfo.InvariantCulture, $" /Prev {first + siblings[at - 1]} 0 R") : string.Empty;
        links += at + 1 < siblings.Count ? string.Create(CultureInfo.InvariantCulture, $" /Next {first + siblings[at + 1]} 0 R") : string.Empty;
        if (children.Count > 0)
        {
            var count = Visible(shape, index, static _ => true) * (entry.Open ? 1 : -1);
            links += string.Create(CultureInfo.InvariantCulture, $" /First {first + children[0]} 0 R /Last {first + children[^1]} 0 R /Count {count}");
        }

        return string.Create(CultureInfo.InvariantCulture, $"<< /Title ({index}){links}{naming} >>");
    }

    /// <summary>Writes a name tree leaf or dictionary entries.</summary>
    /// <param name="shape">The file.</param>
    /// <param name="from">The first name.</param>
    /// <param name="to">The name after the last.</param>
    /// <param name="dictionary">Whether to write dictionary entries rather than a leaf's pairs.</param>
    /// <returns>The entries.</returns>
    private static string Names(Shape shape, int from, int to, bool dictionary)
    {
        var pairs = Enumerable.Range(from, to - from).Select(name => dictionary
            ? $"/n{name.ToString(CultureInfo.InvariantCulture)} {Destination(shape.Names[name] % shape.Pages)}"
            : $"(n{name.ToString(CultureInfo.InvariantCulture)}) {Destination(shape.Names[name] % shape.Pages)}");
        return string.Join(' ', pairs);
    }

    /// <summary>Builds the file.</summary>
    /// <param name="shape">What it holds.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Shape shape)
    {
        var root = FirstPage + shape.Pages;
        var first = root + 1;
        var extra = first + shape.Entries.Length;
        var split = shape.Names.Length == 0 ? 0 : shape.Split % shape.Names.Length;
        var dests = shape.Place switch
        {
            DestsPlace.InCatalog => $" /Dests << {Names(shape, 0, shape.Names.Length, true)} >>",
            DestsPlace.OwnObject => string.Create(CultureInfo.InvariantCulture, $" /Dests {extra} 0 R"),
            _ => string.Create(CultureInfo.InvariantCulture, $" /Names << /Dests {extra} 0 R >>"),
        };
        var kids = string.Join(' ', Enumerable.Range(FirstPage, shape.Pages).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var tops = Enumerable.Range(0, shape.Entries.Length).Where(index => Parent(shape, index) < 0).ToList();
        var ends = tops.Count == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /First {first + tops[0]} 0 R /Last {first + tops[^1]} 0 R");
        var above = shape.Above == RootParent.Absent ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Parent {extra + NumberAt} 0 R");
        var visible = Visible(shape, -1, static _ => true);
        List<string> objects =
        [
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Pages 2 0 R /Outlines {root} 0 R{dests} >>"),
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {shape.Pages} /Kids [{kids}] >>"),
            .. Enumerable.Repeat("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>", shape.Pages),
            string.Create(CultureInfo.InvariantCulture, $"<< /Count {visible}{ends}{above} >>"),
            .. Enumerable.Range(0, shape.Entries.Length).Select(index => Write(shape, index, first)),
        ];
        objects.Add(shape.Place switch
        {
            DestsPlace.Leaf => $"<< /Names [{Names(shape, 0, shape.Names.Length, false)}] >>",
            DestsPlace.Kids => string.Create(CultureInfo.InvariantCulture, $"<< /Kids [{extra + 1} 0 R {extra} 0 R {extra + SecondLeaf} 0 R 7] >>"),
            _ => $"<< {Names(shape, 0, shape.Names.Length, true)} >>",
        });
        objects.Add($"<< /Names [{Names(shape, 0, split, false)}] >>");
        objects.Add($"<< /Names [{Names(shape, split, shape.Names.Length, false)} (odd)] >>");
        objects.Add("7");
        return MiniPdf.Build([.. objects]);
    }

    /// <summary>A generated outline entry.</summary>
    /// <param name="Parent">Chooses the root or an earlier entry.</param>
    /// <param name="Page">Chooses the page or name.</param>
    /// <param name="Naming">How it names it.</param>
    /// <param name="Open">Whether it is open.</param>
    private sealed record Entry(int Parent, int Page, Naming Naming, bool Open);

    /// <summary>A generated file and the pages to delete.</summary>
    /// <param name="Pages">The page count.</param>
    /// <param name="Entries">The outline entries.</param>
    /// <param name="Above">What the outline root's parent is.</param>
    /// <param name="Names">The page of each named destination.</param>
    /// <param name="Place">Where the names are.</param>
    /// <param name="Split">Where the names split between two leaves.</param>
    /// <param name="Deletion">Which pages to delete.</param>
    /// <param name="KeepFirst">Whether the first chosen page is kept after all.</param>
    private sealed record Shape(int Pages, Entry[] Entries, RootParent Above, int[] Names, DestsPlace Place, int Split, bool[] Deletion, bool KeepFirst);
}
