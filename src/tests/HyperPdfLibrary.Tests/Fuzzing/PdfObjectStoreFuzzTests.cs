// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks cache identity, optional context and ownership when an object store is opened and disposed.</summary>
public sealed class PdfObjectStoreFuzzTests
{
    /// <summary>The store closes only sources it owns and never retains scratch objects after disposal.</summary>
    [Test]
    public void StoreLifetimeControlsOnlyOwnedState() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (owns, early) =>
        {
            using var source = new MemoryPdfByteSource(Pdf20TestPdf.Plain());
            var store = new PdfObjectStore(source, owns, new());
            var pool = early ? store.ScratchPools : null;
            using (store)
            {
                if (store.OwnsSourceState != owns || store.CachedObjectStreams != 0 || store.CachedObjectStreamBytes != 0
                    || store.ExistingFontEmbedding is not null || store.ObjectStreamsIfCreated is not null)
                {
                    return false;
                }

                var embedding = store.FontEmbedding;
                var marks = store.PrefetchMarks;
                var key = new PdfDictionary(store);
                store.NameTreeTables.Add(key, []);
                if (store.FontEmbedding != embedding || store.ExistingFontEmbedding != embedding || store.PrefetchMarks != marks
                    || !store.NameTreeTables.TryGetValue(key, out _) || store.ObjectStreamsState != store.ObjectStreamsIfCreated)
                {
                    return false;
                }

                StoreObjectStreams.SetObjectStreamLimits(store, 1, 1);
                if (store.CachedObjectStreams != 0 || store.CachedObjectStreamBytes != 0)
                {
                    return false;
                }
            }

            store.Dispose();
            return store.IsDisposed && source.IsDisposed == owns && store.ExistingFontEmbedding is null
                && store.ScratchPools.IsClosed && (pool is null || store.ScratchPools == pool);
        });
}
