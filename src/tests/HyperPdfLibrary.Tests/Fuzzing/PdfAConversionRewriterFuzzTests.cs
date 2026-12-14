// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks copy-on-write dictionary changes in a conversion's reachable object graph.</summary>
public sealed class PdfAConversionRewriterFuzzTests
{
    /// <summary>A fix may copy a dictionary at the limit but not a dictionary below it.</summary>
    [Test]
    public void DictionaryCopiesRespectTheNestingLimit() =>
        Gen.Bool.Sample(static deeper =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var original = new PdfDictionary(doc.Objects);
            var rewrite = new PdfAConversionRewrite<bool>(true, static (_, dictionary) => dictionary.Clone());
            var result = PdfAConversionRewriter.RewriteValue(rewrite, PdfValue.FromDictionary(original), PdfLimits.MaxNesting + (deeper ? 1 : 0));
            return ReferenceEquals(original, result.AsDictionary()) == deeper;
        });

    /// <summary>Rewriting a stream's dictionary preserves all bytes. The direct or indirect trailer root continues to select the replacement catalog.</summary>
    [Test]
    public void StreamRewritesPreserveThePayloadAndCatalogIdentity() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (payload, directRoot, change) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            var source = new PdfStream(new(store), payload);
            source.Dictionary.Set(KnownName.F, PdfValue.FromBoolean(true));
            var id = StoreEditing.Add(store, PdfValue.FromStream(source));
            var objects = new PdfArray(store);
            for (var i = 0; i < sbyte.MaxValue; i++)
            {
                objects.Add(PdfValue.FromReference(StoreEditing.Add(store, PdfValue.FromInteger(i))));
            }

            var catalog = doc.Catalog.Clone();
            catalog.Set(KnownName.K, PdfValue.FromReference(id));
            catalog.Set(KnownName.F, PdfValue.FromArray(objects));
            if (directRoot)
            {
                store.Trailer.Set(KnownName.Root, default);
            }

            PdfAConversionRewriter.ReplaceCatalog(store, catalog);
            using var budget = FuzzInputs.Budget();
            var changed = PdfAConversionRewriter.Rewrite(
                store,
                change,
                static (edit, dictionary) =>
                {
                    if (!edit || dictionary.Get(KnownName.F).Kind != PdfKind.Boolean)
                    {
                        return null;
                    }

                    var copy = dictionary.Clone();
                    _ = copy.Remove(KnownName.F);
                    return copy;
                },
                budget.Token);
            var stream = store.Catalog.GetStream(KnownName.K)!;
            return changed == (change ? 1 : 0) && stream.Dictionary.ContainsKey(KnownName.F) != change && stream.CopyRawData().AsSpan().SequenceEqual(payload)
                && store.Trailer.GetRaw(KnownName.Root).IsReference != directRoot && source.Dictionary.ContainsKey(KnownName.F);
        });
}
