// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that packed objects are loaded only from a real, readable stream within the parsing depth limit.</summary>
public sealed class StoreObjectStreamsFuzzTests
{
    /// <summary>A free slot and a non-stream object cannot hold packed objects; the index for a real container can be used again.</summary>
    [Test]
    public void OnlyPlainContainersCanSupplyPackedObjects() =>
        Gen.Byte.Sample(static value =>
        {
            const int Packed = 2;
            const int Scalar = 3;
            const int Missing = 4;
            var pdf = new RawPdf().ObjectStream(1, [Packed], [$"{value}"]).Object(Scalar, $"{value}");
            var xref = new XrefTable();
            xref.Set(1, XrefEntryType.InFile, pdf.OffsetOf(1), 0);
            xref.Set(Scalar, XrefEntryType.InFile, pdf.OffsetOf(Scalar), 0);
            using var store = new PdfObjectStore(new MemoryPdfByteSource(pdf.ToArray()), true, xref);
            var container = StoreReading.GetObject(store, new(1, 0));
            StoreCache.Grow(ref store.CacheState, xref.Size);
            store.CacheState[1] = StoreReading.Box(container);
            store.ParseDepthState = StoreParsing.MaxParseDepth;
            try
            {
                _ = StoreObjectStreams.TryLoadFromObjectStream(store, Packed, 1, 0, out _);
                return false;
            }
            catch (PdfException ex) when (ex.Error == PdfError.Format)
            {
                store.ParseDepthState = 0;
            }

            return !StoreObjectStreams.TryLoadFromObjectStream(store, Packed, Missing, 0, out var absent) && absent.IsNull
                && !StoreObjectStreams.TryLoadFromObjectStream(store, Packed, Scalar, 0, out var scalar) && scalar.IsNull
                && StoreObjectStreams.TryLoadFromObjectStream(store, Packed, 1, 0, out var loaded) && loaded.AsInteger() == value
                && StoreObjectStreams.TryLoadFromObjectStream(store, Packed, 1, 0, out var again) && again == loaded && store.CachedObjectStreams == 1;
        });
}
