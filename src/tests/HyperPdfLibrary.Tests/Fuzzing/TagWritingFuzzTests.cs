// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the inferred tags' page marks and structure tree over generated content and elements.</summary>
public sealed class TagWritingFuzzTests
{
    /// <summary>The number of generated pages.</summary>
    private const int Samples = 400;

    /// <summary>The most content fragments in a generated page.</summary>
    private const int MostFragments = 8;

    /// <summary>The most elements in a generated section.</summary>
    private const int MostElements = 5;

    /// <summary>The widest span of a generated table cell.</summary>
    private const int WidestSpan = 3;

    /// <summary>A glyph list too big to keep in an idle pass.</summary>
    private const int LargeScratch = 10_000;

    /// <summary>The content fragments generated.</summary>
    private static readonly string[] Fragments =
    [
        "BT (a) Tj ET\n",
        "/Sh sh\n",
        "BI /W 1 /H 1 /CS /G /BPC 8 ID g EI\n",
        "/Im Do\n",
        "/Fm Do\n",
        "/Ps Do\n",
        "/Missing Do\n",
        "0 0 m 1 1 l S\n",
        "0 0 1 1 re W n\n",
        "0 0 1 1 re W* f\n",
        "q Q\n",
    ];

    /// <summary>Wrapping keeps the units in order and never loses a byte of the page.</summary>
    [Test]
    public void WrappedContentKeepsItsOperators() =>
        Gen.Select(Gen.OneOf(Fragments).Array[0, MostFragments], Gen.Int[0, 2], Gen.Bool).Sample(Wraps, iter: Samples);

    /// <summary>Every element lands in the structure tree and the catalog says the file is tagged.</summary>
    [Test]
    public void SectionsAreWritten()
    {
        var cell = Gen.Select(Gen.Enum<PdfTableScope>(), Gen.Int[1, WidestSpan], Gen.Int[1, WidestSpan], static (scope, rows, columns) => new TagCell(scope, rows, columns));
        var element = Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, cell.Nullable(), Gen.Enum<PdfListNumbering>(), Gen.Int[0, 1]);
        Gen.Select(element.Array[1, MostElements], Gen.Bool).Sample(
            static (elements, marked) => IsTagged(
                [.. elements.Select(static e => new Element(e.Item1, e.Item2, e.Item3, e.Item4, e.Item5, e.Item6))],
                marked),
            iter: Samples);
    }

    /// <summary>A pass with nothing tagged gives an empty tree, and a large scratch buffer is not kept.</summary>
    [Test]
    public void EmptyPassesAreGivenBack() =>
        Gen.Int[LargeScratch, LargeScratch + LargeScratch].Sample(
            static capacity =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                var state = TaggerState.Rent(document, default, document.Objects.ScratchPools, CancellationToken.None);
                _ = state.Scratch.EnsureCapacity(capacity);
                var sections = state.Sections.Length;
                var parents = state.ParentTree.Length;
                TagStructure.FinishTree(state);
                state.Dispose();
                state.Dispose();

                return sections + parents == 0 && state.Scratch.Capacity == 0;
            },
            iter: MostFragments);

    /// <summary>Wraps the units of one page.</summary>
    /// <param name="fragments">The content.</param>
    /// <param name="resources">How much the page's resources name.</param>
    /// <param name="twice">Whether the marks are written over an existing output.</param>
    /// <returns><see langword="true"/> when the units are ordered and the output holds the content.</returns>
    private static bool Wraps(string[] fragments, int resources, bool twice)
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var store = document.Objects;
        var content = Encoding.ASCII.GetBytes(string.Concat(fragments));
        var units = default(RentedList<TagUnit>);
        var output = default(PooledBuffer);
        try
        {
            MarkedContentRewriter.FindUnits(content, store.Names, Resources(store, resources), store, ref units);
            var labels = new TagLabel[units.Count];
            var end = 0;
            for (var i = 0; i < labels.Length; i++)
            {
                if (units[i].Start < end)
                {
                    return false;
                }

                end = units[i].End;
                labels[i] = new(store.Names.Intern("P"u8), twice ? i : -1);
            }

            MarkedContentRewriter.Write(content, units.Span, labels, store.Names, ref output);
            return output.WrittenSpan.Length >= content.Length;
        }
        finally
        {
            units.Dispose();
            output.Dispose();
        }
    }

    /// <summary>Builds page resources naming some XObjects.</summary>
    /// <param name="store">The store.</param>
    /// <param name="shape">None, an empty dictionary, or an image, a form and another kind.</param>
    /// <returns>The resources.</returns>
    private static PdfDictionary? Resources(PdfObjectStore store, int shape)
    {
        if (shape == 0)
        {
            return null;
        }

        var resources = new PdfDictionary(store);
        if (shape == 1)
        {
            return resources;
        }

        var objects = new PdfDictionary(store);
        foreach (var (name, subtype) in new[] { new Entry("Im"u8.ToArray(), "Image"u8.ToArray()), new Entry("Fm"u8.ToArray(), "Form"u8.ToArray()), new Entry("Ps"u8.ToArray(), "PS"u8.ToArray()) })
        {
            var dictionary = new PdfDictionary(store);
            dictionary.Set(KnownName.Subtype, PdfValue.FromName(store.Names.Intern(subtype)));
            objects.Set(store.Names.Intern(name), PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromStream(new(dictionary, [])))));
        }

        resources.Set(KnownName.XObject, PdfValue.FromDictionary(objects));
        return resources;
    }

    /// <summary>Writes one section of elements and finishes the tree.</summary>
    /// <param name="elements">The elements.</param>
    /// <param name="marked">Whether the catalog already has mark information.</param>
    /// <returns><see langword="true"/> when the catalog names the tree and says it is tagged.</returns>
    private static bool IsTagged(Element[] elements, bool marked)
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        if (marked)
        {
            document.Catalog.Set(KnownName.MarkInfo, PdfValue.FromDictionary(new(document.Objects)));
        }

        using var state = TaggerState.Rent(document, default, document.Objects.ScratchPools, CancellationToken.None);
        var labels = new TagLabel[elements.Length];
        var owners = new int[elements.Length];
        var build = new TagBuild(null, [], owners, state.Scratch);
        try
        {
            Fill(ref build, elements, labels, document.Objects);
            TagStructure.AddSection(state, PdfDocumentPages.GetPage(document, 0), ref build, labels, 0);
            TagStructure.FinishTree(state);
        }
        finally
        {
            build.Dispose();
        }

        var catalog = StoreReading.Resolve(document.Objects, document.Objects.Trailer.GetRaw(KnownName.Root)).AsDictionary()!;
        return catalog.ContainsKey(KnownName.StructTreeRoot) && catalog.GetDictionary(KnownName.MarkInfo)!.GetBoolean(OptimizerNames.Marked, false);
    }

    /// <summary>Adds the elements: each may own the next element as its child.</summary>
    /// <param name="build">The element list.</param>
    /// <param name="elements">The elements.</param>
    /// <param name="labels">Receives each unit's label.</param>
    /// <param name="store">The store.</param>
    private static void Fill(ref TagBuild build, Element[] elements, TagLabel[] labels, PdfObjectStore store)
    {
        var tag = store.Names.Intern("P"u8);
        for (var i = 0; i < elements.Length; i++)
        {
            var element = elements[i];
            labels[i] = new(tag, i);
            build.AddOwned(i);
            var size = Math.Min(1 + element.Children, elements.Length - i);
            build.AddNode(new(tag, i, 1, size, element.Figure, element.Language ? "fr" : null, element.Described ? "A picture" : null, element.Cell, element.Numbering));
            if (size == 1)
            {
                continue;
            }

            i++;
            labels[i] = new(tag, i);
            build.AddOwned(i);
            build.AddNode(new(tag, i, 1, 1, false, null, null, null, PdfListNumbering.None));
        }
    }

    /// <summary>An XObject's name and subtype.</summary>
    /// <param name="Name">The resource name.</param>
    /// <param name="Subtype">The subtype.</param>
    private sealed record Entry(byte[] Name, byte[] Subtype);

    /// <summary>One generated element.</summary>
    /// <param name="Figure">Whether it is a figure.</param>
    /// <param name="Language">Whether a language was guessed.</param>
    /// <param name="Described">Whether it has a description.</param>
    /// <param name="Cell">Its table cell, or <see langword="null"/>.</param>
    /// <param name="Numbering">Its list numbering.</param>
    /// <param name="Children">The number of elements under it.</param>
    private sealed record Element(bool Figure, bool Language, bool Described, TagCell? Cell, PdfListNumbering Numbering, int Children);
}
