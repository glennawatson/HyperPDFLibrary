// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the graph numbers every reachable object once, over generated reference shapes.</summary>
public sealed class OptimizerGraphFuzzTests
{
    /// <summary>The number of generated graphs.</summary>
    private const int Samples = 200;

    /// <summary>The deepest nesting generated, past the limit.</summary>
    private const int DeepestNesting = 80;

    /// <summary>The number of an object far past the others, past the largest number table a graph keeps.</summary>
    private const int FarNumber = 1_200_000;

    /// <summary>Reached objects have numbers from one, and nothing else does.</summary>
    [Test]
    public void ReachableObjectsAreNumberedOnce() =>
        Gen.Select(Gen.Int[0, DeepestNesting], Gen.Bool, Gen.Bool).Sample(Numbered, iter: Samples);

    /// <summary>A document whose root is not a reference has no graph to collect.</summary>
    [Test]
    public void UnrootedDocumentsAreRefused() =>
        Gen.Select(Gen.Int, Gen.Bool).Sample(
            static (root, keepEncrypt) =>
            {
                using var store = StoreOpening.Open(TestPdf.Create(1), null);
                store.Trailer.Set(KnownName.Root, PdfValue.FromInteger(root));
                try
                {
                    _ = OptimizerGraph.Collect(store, keepEncrypt, null, new());
                    return false;
                }
                catch (PdfException exception)
                {
                    return exception.Error == PdfError.Format;
                }
            },
            iter: Samples);

    /// <summary>Collects one generated graph.</summary>
    /// <param name="depth">How deeply a reference is nested in the catalog.</param>
    /// <param name="far">Whether an object with a very high number is reached.</param>
    /// <param name="keepEncrypt">Whether /Encrypt is followed.</param>
    /// <returns><see langword="true"/> when the numbering holds.</returns>
    private static bool Numbered(int depth, bool far, bool keepEncrypt)
    {
        using var store = StoreOpening.Open(TestPdf.Create(1), null);
        var target = StoreEditing.Add(store, PdfValue.FromInteger(1));
        if (far)
        {
            target = new(FarNumber, 0);
            StoreEditing.Replace(store, target, PdfValue.FromInteger(1), PdfCacheScopes.None);
        }

        var copy = StoreEditing.Add(store, PdfValue.FromInteger(1));
        var deleted = StoreEditing.Add(store, PdfValue.Null);
        var nested = PdfValue.FromReference(target);
        for (var i = 0; i < depth; i++)
        {
            nested = PdfValue.FromArray(new(store, [nested]));
        }

        var root = store.Trailer.GetRaw(KnownName.Root);
        var catalog = StoreReading.Resolve(store, root).AsDictionary()!;
        catalog.Set(KnownName.Lang, nested);
        catalog.Set(KnownName.Metadata, PdfValue.FromArray(new(store, [PdfValue.FromReference(copy), PdfValue.FromReference(deleted)])));
        var resources = new OptimizerResources();
        var graph = OptimizerGraph.Collect(store, keepEncrypt, null, resources);
        var reached = graph.IsReached(target.Number);
        var sound = graph.GetOldNumber(1) == root.AsReference().Number && !graph.IsReached(int.MaxValue) && !graph.IsReached(deleted.Number);
        var count = graph.Count;
        graph.Return();
        graph.Return();

        // The pool gives the same graph back, now told that one object is a copy of another.
        var aliases = new int[store.Size];
        aliases[copy.Number] = root.AsReference().Number;
        var merged = OptimizerGraph.Collect(store, keepEncrypt, aliases, resources);
        sound = sound && merged.Count == count - 1 && merged.GetValue(1).AsDictionary() is not null && reached == depth < PdfLimits.MaxNesting;
        merged.Return();
        return sound;
    }
}
