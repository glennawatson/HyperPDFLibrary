// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the object sink edits its owner rather than making detached objects.</summary>
public sealed class PdfObjectStoreSinkFuzzTests
{
    /// <summary>A reservation and a direct addition use distinct ids and the owner's font and name tables.</summary>
    [Test]
    public void ReservedObjectsCanReferToLaterAdditions() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var sink = new PdfObjectStoreSink(store);
            var uninitialized = sink.ExistingFontEmbedding;
            var slot = sink.Reserve();
            var payload = sink.Add(PdfValue.FromString(bytes));
            var array = new PdfArray(store, [PdfValue.FromReference(payload)]);
            sink.Set(slot, PdfValue.FromArray(array));
            var copied = StoreReading.GetObject(store, slot).AsArray()!;
            return ReferenceEquals(store, sink.Store) && ReferenceEquals(store, sink.Owner) && ReferenceEquals(store.Names, sink.Names)
                && uninitialized is null && ReferenceEquals(sink.FontEmbedding, sink.ExistingFontEmbedding)
                && slot != payload && copied.Get(0).AsStringBytes().SequenceEqual(bytes);
        });
}
