// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks name and number lookups against enumeration when limits, ordering and references vary.</summary>
public sealed class NameTreeFuzzTests
{
    /// <summary>The maximum number of additional levels explored by the depth check.</summary>
    private const int ExtraDepth = 2;

    /// <summary>More pending nodes than an enumeration retains between reads.</summary>
    private const int Wide = 4097;

    /// <summary>Wide and heavily shared trees release their traversal buffers without changing later lookups.</summary>
    [Test]
    public void WideTreesReturnEachSharedLeafOnce() =>
        Gen.Byte.Sample(
            static extra => CountWide(extra, false) && CountWide(extra, true),
            iter: ExtraDepth);

    /// <summary>A number key is exact; a malformed pair or bad limits in another child cannot hide the matching reference.</summary>
    [Test]
    public void NumberLookupMatchesEnumerationRegardlessOfLimits() =>
        Gen.Select(Gen.SByte, Gen.Bool, Gen.Bool).Sample(static (number, owned, bounded) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var store = owned ? doc.Objects : null;
            var target = doc.Objects.Trailer.GetRaw(KnownName.Root);
            var root = new PdfDictionary(store);
            var leaf = new PdfDictionary(store);
            var wrong = new PdfDictionary(store);
            var kids = new PdfArray(store, [PdfValue.Null, PdfValue.FromDictionary(wrong), PdfValue.FromDictionary(leaf), PdfValue.FromDictionary(root)]);
            root.Set(KnownName.Kids, PdfValue.FromArray(kids));
            if (bounded)
            {
                leaf.Set(KnownName.Limits, PdfValue.FromArray(PdfArray.FromNumbers(store, [number - 1, number - 1])));
                wrong.Set(KnownName.Limits, PdfValue.FromArray(PdfArray.FromNumbers(store, [number, number])));
            }

            const double half = 0.5;
            var pairs = new PdfArray(store);
            PdfValue[] keys = [PdfValue.Null, PdfValue.FromReal(number + half), PdfValue.FromReal(double.MaxValue), PdfValue.FromReal(-double.MaxValue)];
            foreach (var key in keys)
            {
                pairs.Add(key);
                pairs.Add(PdfValue.FromInteger(-1));
            }

            pairs.Add(owned ? PdfValue.FromInteger(number) : PdfValue.FromReal(number));
            pairs.Add(target);
            pairs.Add(PdfValue.FromInteger(number + 1));
            leaf.Set(KnownName.Nums, PdfValue.FromArray(pairs));
            wrong.Set(KnownName.Nums, PdfValue.FromArray(new(store)));
            List<NameTreeEntry> raw = [];
            NameTree.EnumerateNumbersRaw(root, raw);
            var hit = NameTree.FindNumber(root, number);
            return raw.Count == keys.Length + 1 && raw[^1].Value == target && NameTree.FindNumberRaw(root, number) == target
                && (owned ? ReferenceEquals(hit.AsDictionary(), doc.Catalog) : hit == target)
                && NameTree.FindNumberRaw(root, long.MinValue).IsNull && NameTree.FindNumberRaw(leaf, number + 1).IsNull;
        });

    /// <summary>Searching an unsorted leaf or branches with inaccurate limits still returns the value stored under each name.</summary>
    [Test]
    public void UnsortedNameLeavesAreSearchable() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (limits, owned, suffix) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var store = owned ? doc.Objects : null;
            var root = new PdfDictionary(store);
            var kids = new PdfArray(store);
            root.Set(KnownName.Kids, PdfValue.FromArray(kids));
            foreach (var initial in "acf")
            {
                var leaf = new PdfDictionary(store);
                var pairs = new PdfArray(store);
                foreach (var letter in "cab")
                {
                    pairs.Add(PdfValue.FromString([(byte)initial, (byte)letter, suffix]));
                    pairs.Add(PdfValue.FromInteger(letter));
                }

                if (limits)
                {
                    leaf.Set(KnownName.Limits, PdfValue.FromArray(new(store, [pairs.GetRaw(0), pairs.GetRaw(0)])));
                }

                leaf.Set(KnownName.Names, PdfValue.FromArray(pairs));
                kids.Add(PdfValue.FromDictionary(leaf));
            }

            kids.Add(PdfValue.Null);
            kids.Add(PdfValue.FromDictionary(root));
            List<NameTreeEntry> found = [];
            NameTree.Enumerate(root, found);
            return found.TrueForAll(entry => NameTree.Find(root, entry.Key.AsStringBytes()) == entry.Value)
                && NameTree.Find(kids.GetDictionary(0), [0, suffix]).IsNull
                && NameTree.Find(root, [byte.MaxValue, suffix]).IsNull && NameTree.Find(null, []).IsNull;
        });

    /// <summary>Leaf data beyond the nesting limit and cyclic kids do not leak through the fallback lookup.</summary>
    [Test]
    public void DepthLimitAlsoBoundsEnumeration() =>
        Gen.Bool.Sample(static names =>
        {
            var root = new PdfDictionary(null);
            var last = root;
            for (var depth = 0; depth < PdfLimits.MaxPageTreeDepth + ExtraDepth; depth++)
            {
                var next = new PdfDictionary(null);
                last.Set(KnownName.Kids, PdfValue.FromArray(new(null, [PdfValue.FromDictionary(next)])));
                last = next;
            }

            var key = names ? PdfValue.FromString("q"u8.ToArray()) : PdfValue.FromInteger(1);
            last.Set(names ? KnownName.Names : KnownName.Nums, PdfValue.FromArray(new(null, [key, PdfValue.FromInteger(1)])));
            return NameTree.Find(root, "q"u8).IsNull && NameTree.FindNumberRaw(root, 1).IsNull;
        });

    /// <summary>Counts unique leaves under a wide parent.</summary>
    /// <param name="extra">Additional child references.</param>
    /// <param name="shared">Whether every reference points at one leaf.</param>
    /// <returns>Whether enumeration counted each leaf once.</returns>
    private static bool CountWide(byte extra, bool shared)
    {
        using var doc = FormDesignDocuments.OpenPlain(1);
        var store = doc.Objects;
        var root = new PdfDictionary(store);
        var leaf = new PdfDictionary(store);
        leaf.Set(KnownName.Nums, PdfValue.FromArray(PdfArray.FromNumbers(store, [0, 1])));
        var kids = new PdfArray(store, Wide);
        root.Set(KnownName.Kids, PdfValue.FromArray(kids));
        if (!NameTree.FindNumberRaw(root, 0).IsNull || !NameTree.FindNumberRaw(null, 0).IsNull)
        {
            return false;
        }

        for (var i = 0; i < Wide + extra; i++)
        {
            kids.Add(PdfValue.FromDictionary(shared ? leaf : leaf.Clone()));
        }

        List<NameTreeEntry> values = [];
        NameTree.EnumerateNumbers(root, values);
        return values.Count == (shared ? 1 : Wide + extra);
    }
}
