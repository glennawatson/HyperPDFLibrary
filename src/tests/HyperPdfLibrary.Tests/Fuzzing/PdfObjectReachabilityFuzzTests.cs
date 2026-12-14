// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which indirect objects survive pruning when direct containers are shared or cyclic.</summary>
public sealed class PdfObjectReachabilityFuzzTests
{
    /// <summary>A wide array crosses the walk's cancellation checkpoint.</summary>
    [Test]
    public void AliasesAndCyclesPreserveOnlyReachableObjects() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (attach, extra) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            using var budget = FuzzInputs.Budget();
            var store = doc.Objects;
            var expected = PdfObjectReachability.FromTrailer(store, budget.Token);
            var marker = StoreEditing.Add(store, PdfValue.FromInteger(extra));
            var dictionary = new PdfDictionary(store);
            var link = PdfValue.FromDictionary(dictionary);
            var array = new PdfArray(store);
            var elements = PdfValue.FromArray(array);
            array.Add(elements);
            array.Add(PdfValue.FromReference(default));
            array.Add(link);
            dictionary.Set(KnownName.Kids, elements);
            for (var i = 0; i <= byte.MaxValue + extra; i++)
            {
                array.Add(PdfValue.FromReference(marker));
            }

            if (attach)
            {
                doc.Catalog.Set(KnownName.Names, link);
                _ = expected.Add(marker.Number);
            }

            return PdfObjectReachability.FromTrailer(store, budget.Token).SetEquals(expected);
        });
}
