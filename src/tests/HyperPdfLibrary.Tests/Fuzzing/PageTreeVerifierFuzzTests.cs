// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the in-place page editor accepts just trees with one indirect dictionary per position.</summary>
public sealed class PageTreeVerifierFuzzTests
{
    /// <summary>The number of generated trees.</summary>
    private const int Samples = 32;

    /// <summary>Parent and root counts must both agree with the leaves, including in trees with inherited attributes.</summary>
    [Test]
    public void EverySubtreeCountMustAgree() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (innerMatches, rootMatches, reportedMatches, attributes) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var store = doc.Objects;
                var root = store.Catalog.GetDictionary(KnownName.Pages)!;
                var inner = new PdfDictionary(store);
                inner.Set(KnownName.Type, PdfValue.FromName(KnownName.Pages));
                inner.Set(KnownName.Kids, root.GetRaw(KnownName.Kids));
                inner.Set(KnownName.Count, PdfValue.FromInteger(innerMatches ? 1 : 0));
                if (attributes)
                {
                    inner.Set(KnownName.Rotate, PdfValue.FromInteger(1));
                }

                var kids = new PdfArray(store);
                kids.Add(PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromDictionary(inner))));
                root.Set(KnownName.Kids, PdfValue.FromArray(kids));
                root.Set(KnownName.Count, PdfValue.FromInteger(rootMatches ? 1 : 0));
                var accepted = PageTreeVerifier.Verify(store, reportedMatches ? 1 : 0, out var carries);
                return accepted == (innerMatches && rootMatches && reportedMatches) && carries == (attributes || PdfPageTreeWriter.HasInheritable(root));
            },
            iter: Samples);

    /// <summary>Direct kids, repeated pages, loops, missing kids and missing roots cannot be edited in place.</summary>
    [Test]
    public void InvalidTreesUseTheRepairPath() =>
        Gen.Bool.Sample(
            static direct =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var store = doc.Objects;
                var root = store.Catalog.GetDictionary(KnownName.Pages)!;
                var rootRef = store.Catalog.GetRaw(KnownName.Pages);
                var page = root.GetArray(KnownName.Kids)!.GetRaw(0);
                var kids = new PdfArray(store);
                root.Set(KnownName.Kids, PdfValue.FromArray(kids));
                kids.Add(page);
                kids.Add(page);
                const int duplicated = 2;
                root.Set(KnownName.Count, PdfValue.FromInteger(duplicated));
                if (PageTreeVerifier.Verify(store, duplicated, out _))
                {
                    return false;
                }

                foreach (var invalid in new[] { rootRef, StoreReading.Resolve(store, page), PdfValue.Null, PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromInteger(1))) })
                {
                    var single = new PdfArray(store);
                    single.Add(invalid);
                    root.Set(KnownName.Kids, PdfValue.FromArray(single));
                    root.Set(KnownName.Count, PdfValue.FromInteger(1));
                    if (PageTreeVerifier.Verify(store, 1, out _))
                    {
                        return false;
                    }
                }

                _ = root.Remove(KnownName.Kids);
                if (PageTreeVerifier.Verify(store, 1, out _))
                {
                    return false;
                }

                store.Catalog.Set(KnownName.Pages, direct ? PdfValue.FromDictionary(root) : PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromInteger(0))));
                return !PageTreeVerifier.Verify(store, 0, out _);
            },
            iter: Samples);

    /// <summary>A chain at the nesting limit can be edited; an extra intermediate node requires rebuilding it.</summary>
    [Test]
    public void DepthIsBoundedAtTheIntermediateNodes() =>
        Gen.Bool.Sample(
            static atLimit =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                var store = doc.Objects;
                var root = store.Catalog.GetDictionary(KnownName.Pages)!;
                var child = root.GetArray(KnownName.Kids)!.GetRaw(0);
                var depth = atLimit ? PdfLimits.MaxPageTreeDepth : PdfLimits.MaxPageTreeDepth - 1;
                for (var i = 0; i < depth; i++)
                {
                    var node = new PdfDictionary(store);
                    var kids = new PdfArray(store);
                    kids.Add(child);
                    node.Set(KnownName.Kids, PdfValue.FromArray(kids));
                    node.Set(KnownName.Count, PdfValue.FromInteger(1));
                    child = PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromDictionary(node)));
                }

                var top = new PdfArray(store);
                top.Add(child);
                root.Set(KnownName.Kids, PdfValue.FromArray(top));
                return PageTreeVerifier.Verify(store, 1, out _) != atLimit;
            },
            iter: Samples);
}
