// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Classifies changes between objects of every shape.</summary>
public sealed class PdfChangeClassifierShapeFuzzTests
{
    /// <summary>The number of generated changes.</summary>
    private const int Samples = 100_000;

    /// <summary>The catalog's object number.</summary>
    private const int Catalog = 1;

    /// <summary>An object number with no special meaning.</summary>
    private const int Plain = 99;

    /// <summary>The most entries in a generated dictionary.</summary>
    private const int Entries = 4;

    /// <summary>The longest parent chain, which is within the depth the walk follows.</summary>
    private const int LongestChain = 8;

    /// <summary>The change that only adds /Annots.</summary>
    private const string Listed = "annots";

    /// <summary>The keys a generated dictionary may hold.</summary>
    private static readonly KnownName[] Keys =
    [
        KnownName.Type, KnownName.Subtype, KnownName.FT, KnownName.T, KnownName.Kids, KnownName.Parent, KnownName.Rect, KnownName.ByteRange,
        KnownName.V, KnownName.Pages, KnownName.Metadata, KnownName.DSS, KnownName.AcroForm,
    ];

    /// <summary>The values a generated entry may hold.</summary>
    private static readonly KnownName[] Names = [KnownName.Page, KnownName.Pages, KnownName.Annot, KnownName.Metadata, KnownName.Sig, KnownName.Widget, KnownName.Link];

    /// <summary>Gets a generator of one side of a change: absent, a number, or a dictionary.</summary>
    private static Gen<Side> Sides =>
        Gen.Select(Gen.Int[0, 1 + 1], Gen.Select(Gen.Int[0, Keys.Length - 1], Gen.Int[0, Names.Length - 1]).Array[0, Entries])
            .Select(static (kind, entries) => new Side(kind, Array.ConvertAll(entries, static entry => new Entry(entry.Item1, entry.Item2))));

    /// <summary>Every change gets a kind that depends only on the two sides.</summary>
    [Test]
    public void EveryShapeIsClassified()
    {
        using var document = StructureDocuments.Open(string.Empty);
        var classifier = PdfChangeClassifier.Classify(document);
        Gen.Select(Sides, Sides, Gen.Bool, Gen.Bool).Sample(
            (original, other, catalog, same) =>
            {
                var number = catalog ? Catalog : Plain;
                var current = same ? original : other;
                var first = classifier.ClassifyObject(number, Build(original), Build(current));
                return classifier.ClassifyObject(number, Build(original), Build(current)) == first;
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>A new page is a page change and a new /Annots alone is an annotation change; fields and other objects classify the same way twice.</summary>
    [Test]
    public void AddedDeletedAndChangedObjectsAreClassified()
    {
        using var document = StructureDocuments.Open(string.Empty);
        var classifier = PdfChangeClassifier.Classify(document);
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("page", "typed field", "named field", "other")),
            Gen.Const(shape.Pick("added", "deleted", Listed)),
            Gen.Int)).Sample(
            (kind, change, value) =>
            {
                var dictionary = new PdfDictionary(null);
                dictionary.Set(KnownName.Q, PdfValue.FromInteger(value));
                Describe(dictionary, kind);
                var changed = dictionary.Clone();
                changed.Set(KnownName.Annots, PdfValue.FromArray(new(null)));
                var before = change == "added" ? default : PdfValue.FromDictionary(dictionary);
                var after = change == "deleted" ? default : PdfValue.FromDictionary(changed);
                var kinds = classifier.ClassifyObject(Plain, before, after);
                var page = change == Listed ? PdfChangeKinds.Annotations : PdfChangeKinds.PageChanges;
                return kinds == classifier.ClassifyObject(Plain, before, after) && (kind != "page" || kinds == page);
            },
            threads: 1);
    }

    /// <summary>A field type is found through the parents, and a chain without one has none.</summary>
    [Test]
    public void ALoopingParentChainHasNoType() =>
        Gen.Select(Gen.Int[1, LongestChain], Gen.Int[0, LongestChain], Gen.Bool, Gen.Int[0, LongestChain]).Sample(
            static (length, typed, looped, back) =>
            {
                var chain = new PdfDictionary[length];
                for (var i = 0; i < length; i++)
                {
                    chain[i] = new(null);
                }

                for (var i = 0; i < length - 1; i++)
                {
                    chain[i].Set(KnownName.Parent, PdfValue.FromDictionary(chain[i + 1]));
                }

                if (looped)
                {
                    chain[^1].Set(KnownName.Parent, PdfValue.FromDictionary(chain[back % length]));
                }

                if (typed < length)
                {
                    chain[typed].Set(KnownName.FT, PdfValue.FromName(KnownName.Sig));
                }

                return PdfChangeClassifier.FieldType(chain[0]).IsNone == typed >= length;
            },
            iter: Samples);

    /// <summary>Gives a dictionary the entries of a page or a field.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="kind">What it describes.</param>
    private static void Describe(PdfDictionary dictionary, string kind)
    {
        if (kind == "page")
        {
            dictionary.Set(KnownName.Type, PdfValue.FromName(KnownName.Page));
        }
        else if (kind == "typed field")
        {
            dictionary.Set(KnownName.FT, PdfValue.FromName(KnownName.Sig));
        }
        else if (kind == "named field")
        {
            dictionary.Set(KnownName.T, PdfValue.FromString("n"u8.ToArray()));
            dictionary.Set(KnownName.Kids, PdfValue.FromArray(new(null)));
        }
    }

    /// <summary>Builds one side of a change.</summary>
    /// <param name="side">The description.</param>
    /// <returns>The value.</returns>
    private static PdfValue Build(Side side)
    {
        if (side.Kind == 0)
        {
            return default;
        }

        if (side.Kind == 1)
        {
            return PdfValue.FromInteger(side.Entries.Length);
        }

        var dictionary = new PdfDictionary(null);
        foreach (var entry in side.Entries)
        {
            dictionary.Set(Keys[entry.Key], PdfValue.FromName(Names[entry.Value]));
        }

        return PdfValue.FromDictionary(dictionary);
    }

    /// <summary>One entry of a dictionary.</summary>
    /// <param name="Key">The key's position.</param>
    /// <param name="Value">The value's position.</param>
    private sealed record Entry(int Key, int Value);

    /// <summary>One side of a change.</summary>
    /// <param name="Kind">Absent, a number or a dictionary.</param>
    /// <param name="Entries">The dictionary's entries.</param>
    private sealed record Side(int Kind, Entry[] Entries);
}
