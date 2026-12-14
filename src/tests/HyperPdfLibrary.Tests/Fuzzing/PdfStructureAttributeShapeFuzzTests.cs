// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks changing a tag's attributes over generated tags, attribute lists and values.</summary>
public sealed class PdfStructureAttributeShapeFuzzTests
{
    /// <summary>The most attribute objects in a list.</summary>
    private const int MostObjects = 3;

    /// <summary>The largest span tried, either side of the smallest allowed.</summary>
    private const int LargestSpan = 4;

    /// <summary>The number of tags tried.</summary>
    private const int Samples = 3000;

    /// <summary>The table attributes' owner.</summary>
    private const string Table = "Table";

    /// <summary>The attribute owners.</summary>
    private static readonly string[] Owners = [Table, "List", "Layout"];

    /// <summary>The structure types a tag may be given.</summary>
    private static readonly string[] Types = ["TH", "TD", "L", "P"];

    /// <summary>The list numberings that are accepted.</summary>
    private static readonly string[] Numberings =
    [
        "None", "Unordered", "Ordered", "Disc", "Circle", "Square", "Decimal", "UpperRoman", "LowerRoman", "UpperAlpha", "LowerAlpha", "Description",
    ];

    /// <summary>The placements that are accepted.</summary>
    private static readonly string[] Placements = ["Block", "Inline", "Before", "Start", "End"];

    /// <summary>One item of an attribute list: an attribute object of an owner with some entries, or a number.</summary>
    private static readonly Gen<Item> Items = Gen.Select(Gen.Int[-1, Owners.Length - 1], Gen.Bool, Gen.Bool, static (owner, scope, span) => new Item(owner, scope, span));

    /// <summary>A change to make.</summary>
    private static readonly Gen<Change> Changes = Gen.Select(
        Gen.Enum<Attribute>(),
        Gen.Int[-1, Numberings.Length + 1],
        Gen.Int[0, LargestSpan],
        Gen.Int[0, LargestSpan],
        static (attribute, value, rows, columns) => new Change(attribute, value, rows, columns));

    /// <summary>How a tag's attributes are written.</summary>
    private enum Layout
    {
        /// <summary>No attributes.</summary>
        Absent = 0,

        /// <summary>One attribute object.</summary>
        Single = 1,

        /// <summary>A list.</summary>
        List = 2,

        /// <summary>A value that holds no attributes.</summary>
        Junk = 3,
    }

    /// <summary>Which attribute is changed.</summary>
    private enum Attribute
    {
        /// <summary>A header cell's scope.</summary>
        Scope = 0,

        /// <summary>A list's numbering.</summary>
        Numbering = 1,

        /// <summary>An element's placement.</summary>
        Placement = 2,

        /// <summary>A cell's spans.</summary>
        Spans = 3,
    }

    /// <summary>
    /// A change the tag and value allow is read back from the tag's first attribute object of that owner and keeps every other
    /// object; any other change is refused.
    /// </summary>
    [Test]
    public void AChangeIsMadeOrRefused() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Int[0, Types.Length - 1],
            Gen.Const(shape.Pick(Enum.GetValues<Layout>())),
            Items.Array[1, MostObjects],
            Gen.Const(shape.Flag()),
            Changes)).Sample(
            static (type, layout, items, inline, change) =>
            {
                var attributes = Write(layout, items);
                using var document = PdfDocumentReader.Open(File(Types[type], attributes, inline), null);
                var element = Find(document);
                var allowed = !inline && Allows(Types[type], change);
                var before = Owned(element.Dictionary).Count;
                try
                {
                    Apply(document, element, change);
                }
                catch (ArgumentException)
                {
                    return !allowed;
                }

                var after = Owned(Find(document).Dictionary);
                return allowed && after.Count >= before && Targets(change).All(target => Holds(document.Objects, after, target));
            },
            iter: Samples);

    /// <summary>Removing an entry no attribute object holds adds nothing, whether the tag has one object or a list.</summary>
    [Test]
    public void RemovingAnAbsentEntryAddsNothing() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(Enum.GetValues<Attribute>())),
            Gen.Const(shape.Flag()),
            Gen.Bool,
            Gen.Bool)).Sample(static (attribute, list, scope, span) =>
        {
            // The tag's object belongs to the next owner along, so the edited owner has none.
            var edited = attribute switch
            {
                Attribute.Scope => new TagOwner("TH", Table),
                Attribute.Numbering => new TagOwner("L", "List"),
                Attribute.Placement => new TagOwner("P", "Layout"),
                _ => new TagOwner("TD", Table),
            };
            var owner = (Array.IndexOf(Owners, edited.Owner) + 1) % Owners.Length;
            var written = Write(list ? Layout.List : Layout.Single, [new(owner, scope, span)]);
            using var document = PdfDocumentReader.Open(File(edited.Type, written, false), null);
            var value = attribute == Attribute.Scope ? (int)PdfTableScope.None : -1;
            Apply(document, Find(document), new(attribute, value, attribute == Attribute.Spans ? 1 : 0, 1));
            return Owned(Find(document).Dictionary).Count == 1;
        });

    /// <summary>Only a list takes a numbering, and only a known one.</summary>
    [Test]
    public void OnlyAKnownListNumberingIsWritten() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("L", "P")),
            Gen.Const(shape.Pick("Disc", string.Empty, null, "Bogus")),
            Gen.Bool)).Sample(static (type, numbering, scope) =>
        {
            using var document = PdfDocumentReader.Open(File(type, Write(Layout.Single, [new(0, scope, false)]), false), null);
            var allowed = type == "L" && numbering != "Bogus";
            try
            {
                PdfDocumentStructureEditing.SetListNumbering(document, Find(document), numbering);
            }
            catch (ArgumentException)
            {
                return !allowed;
            }

            return allowed;
        });

    /// <summary>Writes a tag's attributes.</summary>
    /// <param name="layout">How they are written.</param>
    /// <param name="items">The attribute objects.</param>
    /// <returns>The entry.</returns>
    private static string Write(Layout layout, Item[] items) => layout switch
    {
        Layout.Single => $"/A {Write(items[0])}",
        Layout.List => $"/A [{string.Join(' ', items.Select(Write))}]",
        Layout.Junk => "/A 7",
        _ => string.Empty,
    };

    /// <summary>Writes one item of an attribute list.</summary>
    /// <param name="item">The item.</param>
    /// <returns>A dictionary, or a number.</returns>
    private static string Write(Item item)
    {
        if (item.Owner < 0)
        {
            return "0";
        }

        var scope = item.Scope ? " /Scope /Row /ListNumbering /Disc /Placement /Block" : string.Empty;
        var span = item.Span ? " /RowSpan 3 /ColSpan 3" : string.Empty;
        return $"<< /O /{Owners[item.Owner]}{scope}{span} >>";
    }

    /// <summary>Builds a tagged file with one tag under the document tag.</summary>
    /// <param name="type">The tag's type.</param>
    /// <param name="attributes">Its attributes.</param>
    /// <param name="inline">Whether it is written inside its parent.</param>
    /// <returns>The file.</returns>
    private static byte[] File(string type, string attributes, bool inline)
    {
        var tag = $"<< /Type /StructElem /S /{type} /P 5 0 R {attributes} >>";
        return MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            "<< /Type /StructTreeRoot /K 5 0 R >>",
            $"<< /Type /StructElem /S /Document /P 4 0 R /K [{(inline ? tag : "6 0 R")}] >>",
            tag);
    }

    /// <summary>Gets the tag under the document tag.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The tag.</returns>
    private static PdfStructureElement Find(PdfDocument document) => PdfDocumentTagged.GetStructureTree(document)!.Roots.Single().Kids[0].Element!;

    /// <summary>Determines whether a tag of a type takes a change.</summary>
    /// <param name="type">The type.</param>
    /// <param name="change">The change.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool Allows(string type, Change change) => change.Attribute switch
    {
        Attribute.Scope => type == "TH" && change.Value <= (int)PdfTableScope.Both && change.Value >= 0,
        Attribute.Numbering => type == "L" && change.Value < Numberings.Length,
        Attribute.Placement => change.Value < Placements.Length,
        _ => type is "TH" or "TD" && change.Rows > 0 && change.Columns > 0,
    };

    /// <summary>Gets the name a change gives: none below the list, an unknown one past it.</summary>
    /// <param name="names">The names.</param>
    /// <param name="value">The index.</param>
    /// <returns>The name, or null.</returns>
    private static string? Name(string[] names, int value)
    {
        if (value < 0)
        {
            return null;
        }

        return value < names.Length ? names[value] : "Unknown";
    }

    /// <summary>Makes a change.</summary>
    /// <param name="document">The document.</param>
    /// <param name="element">The tag.</param>
    /// <param name="change">The change.</param>
    private static void Apply(PdfDocument document, PdfStructureElement element, Change change)
    {
        switch (change.Attribute)
        {
            case Attribute.Scope:
            {
                PdfDocumentStructureEditing.SetTableScope(document, element, change.Value < 0 ? (PdfTableScope)byte.MaxValue : (PdfTableScope)change.Value);
                break;
            }

            case Attribute.Numbering:
            {
                PdfDocumentStructureEditing.SetListNumbering(document, element, Name(Numberings, change.Value) ?? (change.Rows == 0 ? string.Empty : null));
                break;
            }

            case Attribute.Placement:
            {
                PdfDocumentStructureEditing.SetPlacement(document, element, Name(Placements, change.Value) ?? (change.Rows == 0 ? string.Empty : null));
                break;
            }

            default:
            {
                PdfDocumentStructureEditing.SetCellSpans(document, element, change.Rows, change.Columns);
                break;
            }
        }
    }

    /// <summary>Gets what an allowed change should leave behind.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The entries: names start with a slash, and null means absent.</returns>
    private static Target[] Targets(Change change) => change.Attribute switch
    {
        Attribute.Scope => [new(Table, "Scope", change.Value == (int)PdfTableScope.None ? null : $"/{(PdfTableScope)change.Value}")],
        Attribute.Numbering => [new("List", "ListNumbering", change.Value < 0 ? null : $"/{Numberings[change.Value]}")],
        Attribute.Placement => [new("Layout", "Placement", change.Value < 0 ? null : $"/{Placements[change.Value]}")],
        _ => [new(Table, "RowSpan", Span(change.Rows)), new(Table, "ColSpan", Span(change.Columns))],
    };

    /// <summary>Writes a span, which is left out when it is one.</summary>
    /// <param name="span">The span.</param>
    /// <returns>The value, or null.</returns>
    private static string? Span(int span) => span == 1 ? null : span.ToString(CultureInfo.InvariantCulture);

    /// <summary>Gets a tag's attribute objects.</summary>
    /// <param name="dictionary">The tag.</param>
    /// <returns>The objects.</returns>
    private static List<PdfDictionary> Owned(PdfDictionary dictionary)
    {
        var value = dictionary.Get(KnownName.A);
        if (value.AsDictionary() is { } single)
        {
            return [single];
        }

        var list = new List<PdfDictionary>();
        for (var i = 0; i < (value.AsArray()?.Count ?? 0); i++)
        {
            if (value.AsArray()!.GetDictionary(i) is { } item)
            {
                list.Add(item);
            }
        }

        return list;
    }

    /// <summary>Determines whether the first attribute object of an owner holds what a change should leave.</summary>
    /// <param name="store">The objects.</param>
    /// <param name="objects">The attribute objects.</param>
    /// <param name="target">The expected entry.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool Holds(PdfObjectStore store, List<PdfDictionary> objects, Target target)
    {
        var owner = store.Names.Intern(target.Owner);
        var found = objects.Find(item => item.GetName(KnownName.O) == owner);
        var actual = found?.Get(store.Names.Intern(target.Key)) ?? default;
        if (target.Value is not { } expected)
        {
            return actual.IsNull;
        }

        return expected.StartsWith('/')
            ? actual.AsName() == store.Names.Intern(expected[1..])
            : actual.AsInteger() == long.Parse(expected, CultureInfo.InvariantCulture);
    }

    /// <summary>One item of a generated attribute list.</summary>
    /// <param name="Owner">The owner's index, or below zero for a number instead of an object.</param>
    /// <param name="Scope">Whether it has named entries.</param>
    /// <param name="Span">Whether it has spans.</param>
    private sealed record Item(int Owner, bool Scope, bool Span);

    /// <summary>A tag type and the attribute owner an edit of it writes.</summary>
    /// <param name="Type">The tag type.</param>
    /// <param name="Owner">The owner.</param>
    private sealed record TagOwner(string Type, string Owner);

    /// <summary>A generated change.</summary>
    /// <param name="Attribute">Which attribute.</param>
    /// <param name="Value">The index of the value.</param>
    /// <param name="Rows">The rows.</param>
    /// <param name="Columns">The columns.</param>
    private sealed record Change(Attribute Attribute, int Value, int Rows, int Columns);

    /// <summary>An expected entry.</summary>
    /// <param name="Owner">The owner.</param>
    /// <param name="Key">The key.</param>
    /// <param name="Value">The value, or null when it should be absent.</param>
    private sealed record Target(string Owner, string Key, string? Value);
}
