// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks building, inserting and removing in name and number trees against a sorted dictionary.</summary>
public sealed class PdfTreeEditingModelFuzzTests
{
    /// <summary>The entries of a full two level tree.</summary>
    private const int Full = PdfTreeEditing.MaxNodeEntries * PdfTreeEditing.MaxNodeEntries;

    /// <summary>The largest key tried.</summary>
    private const int LargestKey = 3000;

    /// <summary>The most changes made to one tree.</summary>
    private const int MostChanges = 80;

    /// <summary>The most entries removed in a run.</summary>
    private const int LongestRun = 200;

    /// <summary>The number of trees tried.</summary>
    private const int Samples = 150;

    /// <summary>The object number of a damaged tree's root.</summary>
    private const int Root = 4;

    /// <summary>An object number the damaged file does not have.</summary>
    private const int Absent = 99;

    /// <summary>The most kids of a damaged tree.</summary>
    private const int MostKids = 4;

    /// <summary>The number of damaged trees tried.</summary>
    private const int DamagedSamples = 2000;

    /// <summary>How many entries a tree starts with: few, around a node, around a full two levels, or any.</summary>
    private static readonly Gen<int> Sizes = Gen.OneOf(
        Gen.Int[0, PdfTreeEditing.MaxNodeEntries + 1],
        Gen.Int[Full - 1, Full + PdfTreeEditing.MaxNodeEntries],
        Gen.Int[0, LargestKey]);

    /// <summary>A change: put or take a key, or take a run of keys so nodes empty out.</summary>
    private static readonly Gen<Change> Changes = Gen.Select(Gen.Bool, Gen.Int[0, LargestKey], Gen.Int[1, LongestRun], static (put, key, run) => new Change(put, key, put ? 1 : run));

    /// <summary>What a damaged tree's root is.</summary>
    private enum RootKind
    {
        /// <summary>A node with kids.</summary>
        Branch = 0,

        /// <summary>An empty leaf.</summary>
        Empty = 1,

        /// <summary>No object at all.</summary>
        Missing = 2,
    }

    /// <summary>How one kid of a damaged tree is written.</summary>
    private enum KidKind
    {
        /// <summary>A leaf with its limits.</summary>
        Sound = 0,

        /// <summary>A leaf without limits.</summary>
        Unlimited = 1,

        /// <summary>A node with limits and no entries.</summary>
        Hollow = 2,

        /// <summary>A reference to nothing.</summary>
        Missing = 3,

        /// <summary>A leaf written inside the root.</summary>
        Inline = 4,
    }

    /// <summary>A tree holds what a sorted dictionary given the same changes holds.</summary>
    /// <param name="cancellationToken">Cancels building.</param>
    [Test]
    public void ATreeMatchesASortedDictionary(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Sizes, Changes.Array[0, MostChanges]).Sample(
            (numeric, size, changes) => Run(numeric, size, changes, cancellationToken),
            iter: Samples);

    /// <summary>A damaged tree is either changed as asked, or left without any edit.</summary>
    [Test]
    public void DamagedTreesAreChangedOrLeftAlone() =>
        Gen.Select(Gen.Enum<RootKind>(), Gen.Enum<KidKind>().Array[0, MostKids], Gen.Int[0, MostKids + MostKids], Gen.Bool).Sample(
            static (rootKind, kids, key, insert) =>
            {
                var listed = string.Join(' ', kids.Select(Listed));
                var objects = kids.Select(Body).Prepend(rootKind == RootKind.Branch ? $"<< /Kids [{listed}] >>" : "<< >>").ToArray();
                using var document = StructureDocuments.Open(string.Empty, objects);
                using var transaction = PdfDocumentEditing.BeginEdit(document, "Change a damaged tree");
                var edits = new PdfObjectEdits(transaction, document.Objects);
                var root = new PdfObjectId(rootKind == RootKind.Missing ? Absent : Root, 0);
                var value = PdfValue.FromInteger(key);
                if (!insert)
                {
                    var removed = PdfTreeEditing.TryRemove(edits, root, value, true);
                    return removed == PdfTreeEditing.TreeEditResult.Done || edits.Count == 0;
                }

                if (!PdfTreeEditing.TryInsert(edits, root, value, value, true))
                {
                    return edits.Count == 0;
                }

                edits.Flush();
                var read = new List<NameTreeEntry>();
                NameTree.EnumerateNumbers(edits.Peek(root), read);
                return read.Exists(entry => entry.Key.AsInt32() == key);
            },
            iter: DamagedSamples);

    /// <summary>Sorting keeps the last entry of each key, in key order, and drops keys of the wrong kind.</summary>
    /// <param name="cancellationToken">Cancels sorting.</param>
    [Test]
    public void EntriesAreSortedAndDeduplicated(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Select(Gen.Bool, Gen.Int[0, MostChanges]).Array[0, LongestRun]).Sample(
            (numeric, keys) =>
            {
                List<NameTreeEntry> entries = [.. keys.Select(static (key, i) => new NameTreeEntry(Key(key.Item1, key.Item2), PdfValue.FromInteger(i)))];
                PdfTreeEditing.SortAndDeduplicate(entries, numeric, cancellationToken);
                var model = new SortedDictionary<int, int>();
                for (var i = 0; i < keys.Length; i++)
                {
                    if (keys[i].Item1 == numeric)
                    {
                        model[keys[i].Item2] = i;
                    }
                }

                return entries.Select(static entry => entry.Value.AsInt32()).SequenceEqual(model.Values);
            });

    /// <summary>Writes a root's entry for a kid; each kid holds two keys of its own.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="index">The kid.</param>
    /// <returns>The entry.</returns>
    private static string Listed(KidKind kind, int index) => kind switch
    {
        KidKind.Missing => "99 0 R",
        KidKind.Inline => Body(KidKind.Sound, index),
        _ => string.Create(CultureInfo.InvariantCulture, $"{Root + 1 + index} 0 R"),
    };

    /// <summary>Writes a kid's object.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="index">The kid.</param>
    /// <returns>The body.</returns>
    private static string Body(KidKind kind, int index)
    {
        var first = index + index;
        var second = first + 1;
        var limits = kind == KidKind.Unlimited ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"/Limits [{first} {second}]");
        var pairs = kind == KidKind.Hollow ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"/Nums [{first} {first} {second} {second}]");
        return $"<< {pairs} {limits} >>";
    }

    /// <summary>Makes a key; names are padded so that their order is the number's.</summary>
    /// <param name="numeric">Whether the tree is a number tree.</param>
    /// <param name="key">The key.</param>
    /// <returns>The value.</returns>
    private static PdfValue Key(bool numeric, int key) =>
        numeric ? PdfValue.FromInteger(key) : PdfValue.FromString(Encoding.ASCII.GetBytes(key.ToString("D6", CultureInfo.InvariantCulture)));

    /// <summary>Builds a tree, changes it, and compares it with the model.</summary>
    /// <param name="numeric">Whether it is a number tree.</param>
    /// <param name="size">The entries it starts with.</param>
    /// <param name="changes">The changes.</param>
    /// <param name="cancellationToken">Cancels building.</param>
    /// <returns><see langword="true"/> when the two agree.</returns>
    private static bool Run(bool numeric, int size, Change[] changes, CancellationToken cancellationToken)
    {
        using var document = StructureDocuments.Open(string.Empty);
        using var transaction = PdfDocumentEditing.BeginEdit(document, "Edit a tree");
        var edits = new PdfObjectEdits(transaction, document.Objects);
        var model = new SortedDictionary<int, int>(Enumerable.Range(0, size).ToDictionary(static i => i, static i => i));
        var entries = model.Select(pair => new NameTreeEntry(Key(numeric, pair.Key), PdfValue.FromInteger(pair.Value))).ToList();
        var root = PdfTreeEditing.Build(edits, entries, numeric, default, cancellationToken);
        foreach (var change in changes)
        {
            if (!Apply(edits, root, numeric, change, model))
            {
                return false;
            }
        }

        edits.Flush();
        var read = new List<NameTreeEntry>();
        if (numeric)
        {
            NameTree.EnumerateNumbers(edits.Peek(root), read);
        }
        else
        {
            NameTree.Enumerate(edits.Peek(root), read);
        }

        return read.Select(static entry => entry.Value.AsInt32()).SequenceEqual(model.Values);
    }

    /// <summary>Makes a change to the tree and the model.</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="root">The tree.</param>
    /// <param name="numeric">Whether it is a number tree.</param>
    /// <param name="change">The change.</param>
    /// <param name="model">The model.</param>
    /// <returns><see langword="true"/> when the tree answered as the model did.</returns>
    private static bool Apply(PdfObjectEdits edits, PdfObjectId root, bool numeric, Change change, SortedDictionary<int, int> model)
    {
        for (var key = change.Key; key < change.Key + change.Run; key++)
        {
            if (change.Put)
            {
                model[key] = -key;
                if (!PdfTreeEditing.TryInsert(edits, root, Key(numeric, key), PdfValue.FromInteger(-key), numeric))
                {
                    return false;
                }
            }
            else
            {
                var expected = model.Remove(key) ? PdfTreeEditing.TreeEditResult.Done : PdfTreeEditing.TreeEditResult.NotFound;
                if (PdfTreeEditing.TryRemove(edits, root, Key(numeric, key), numeric) != expected)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>A generated change.</summary>
    /// <param name="Put">Whether to put rather than take.</param>
    /// <param name="Key">The first key.</param>
    /// <param name="Run">The number of keys.</param>
    private sealed record Change(bool Put, int Key, int Run);
}
