// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks insertion, splitting and removal against the page sequence and descendant counts.</summary>
public sealed class PdfPageTreeEditorFuzzTests
{
    /// <summary>The number of trees built by the splitting property.</summary>
    private const int Samples = 12;

    /// <summary>Overflowing a root and then one of its new children keeps every leaf exactly once and its parent correct.</summary>
    [Test]
    public void SplitsAndRemovalsPreservePageOrder() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (append, odd, inherit) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var store = doc.Objects;
                var set = PdfDocumentPages.GetPageSet(doc);
                var root = store.Catalog.GetDictionary(KnownName.Pages)!;
                var original = root.GetArray(KnownName.Kids)!.GetRaw(0);
                var template = StoreReading.Resolve(store, original).AsDictionary()!;
                List<PdfValue> model = [original];
                using var transaction = PdfDocumentEditing.BeginEdit(doc, "Edit balanced tree");
                for (var pass = 0; pass <= 1; pass++)
                {
                    var count = PdfPageTreeWriter.FanOut + (odd ? 1 : 0);
                    var index = append ? model.Count : 0;
                    using var path = PdfPageTreeEditor.Locate(store, set, index, count)!;
                    if (pass == 1 && inherit)
                    {
                        path.Deepest.Node.Set(KnownName.Rotate, PdfValue.FromInteger(0));
                    }

                    var added = new PdfValue[count];
                    for (var i = 0; i < added.Length; i++)
                    {
                        added[i] = PdfValue.FromReference(transaction.Add(PdfValue.FromDictionary(template.Clone())));
                    }

                    PdfPageTreeEditor.Insert(transaction, store, path, added);
                    model.InsertRange(index, added);
                    if (!PageTreeVerifier.Verify(store, model.Count, out _))
                    {
                        return false;
                    }
                }

                while (model.Count > 1)
                {
                    var index = append ? model.Count - 1 : 0;
                    using var path = PdfPageTreeEditor.Locate(store, set, index, 0)!;
                    var page = path.Deepest.Node.GetArray(KnownName.Kids)!.GetRaw(path.InsertAt);
                    if (page.AsReference() != model[index].AsReference() || StoreReading.Resolve(store, page).AsDictionary()!.GetRaw(KnownName.Parent).AsReference() != path.Deepest.Id
                        || !PdfPageTreeEditor.Remove(transaction, store, index))
                    {
                        return false;
                    }

                    model.RemoveAt(index);
                }

                return PageTreeVerifier.Verify(store, 1, out _) && !PdfPageTreeEditor.Remove(transaction, store, 1);
            },
            iter: Samples);

    /// <summary>Negative positions, excessive counts and positions past the tree cannot produce a usable path.</summary>
    [Test]
    public void InvalidPositionsAndCountsAreRejected() =>
        Gen.Byte.Sample(static extra =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var store = doc.Objects;
            var set = PdfDocumentPages.GetPageSet(doc);
            using var beyond = PdfPageTreeEditor.Locate(store, set, doc.PageCount + extra + 1, 1);
            using var overflowing = PdfPageTreeEditor.Locate(store, set, 0, int.MaxValue - extra);
            using var negative = PdfPageTreeEditor.Locate(store, set, -1, 1);
            return beyond is null && overflowing is null && negative is null;
        });

    /// <summary>A tree grown by batches of any size at any position, until its nodes hold nodes, keeps every count right.</summary>
    [Test]
    public void AThreeLevelTreeKeepsItsCounts() =>
        Gen.Select(
            Gen.OneOf(Gen.Const(PdfPageTreeWriter.FanOut), Gen.Int[1, PdfPageTreeWriter.FanOut]),
            Gen.UInt,
            static (count, position) => new Batch(count, position)).Array[PdfPageTreeWriter.FanOut, PdfPageTreeWriter.FanOut + PdfPageTreeWriter.FanOut].Sample(
            static batches =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var store = doc.Objects;
                var set = PdfDocumentPages.GetPageSet(doc);
                var original = store.Catalog.GetDictionary(KnownName.Pages)!.GetArray(KnownName.Kids)!.GetRaw(0);
                var template = StoreReading.Resolve(store, original).AsDictionary()!;
                using var transaction = PdfDocumentEditing.BeginEdit(doc, "Grow tree");
                var total = 1;
                foreach (var batch in batches)
                {
                    using var path = PdfPageTreeEditor.Locate(store, set, (int)(batch.Position % (uint)(total + 1)), batch.Count)!;
                    var added = new PdfValue[batch.Count];
                    for (var i = 0; i < added.Length; i++)
                    {
                        added[i] = PdfValue.FromReference(transaction.Add(PdfValue.FromDictionary(template.Clone())));
                    }

                    PdfPageTreeEditor.Insert(transaction, store, path, added);
                    total += batch.Count;
                }

                return PageTreeVerifier.Verify(store, total, out _);
            },
            iter: Samples);

    /// <summary>A tree whose counts do not agree is refused, and stays refused.</summary>
    [Test]
    public void AnUnsoundTreeIsNeverEditedInPlace() =>
        Gen.Int[0, byte.MaxValue].Sample(static count =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var store = doc.Objects;
            var set = PdfDocumentPages.GetPageSet(doc);
            store.Catalog.GetDictionary(KnownName.Pages)!.Set(KnownName.Count, PdfValue.FromInteger(count + 1 + 1));
            using var path = PdfPageTreeEditor.Locate(store, set, 0, 1);
            return path is null && !PdfPageTreeEditor.CanMove(store, set);
        });

    /// <summary>Pages move in place only when no node passes an attribute down to its kids.</summary>
    [Test]
    public void ATreeThatPassesAttributesDownIsNotMovedInPlace() =>
        Gen.Bool.Sample(static inherit =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var store = doc.Objects;
            var set = PdfDocumentPages.GetPageSet(doc);
            var root = store.Catalog.GetDictionary(KnownName.Pages)!;
            foreach (var key in PdfPageTreeWriter.InheritableKeys)
            {
                _ = root.Remove(key);
            }

            if (inherit)
            {
                root.Set(KnownName.Rotate, PdfValue.FromInteger(0));
            }

            return PdfPageTreeEditor.CanMove(store, set) != inherit;
        });

    /// <summary>One batch of pages to add.</summary>
    /// <param name="Count">The number of pages.</param>
    /// <param name="Position">A number that picks where they go.</param>
    private sealed record Batch(int Count, uint Position);
}
