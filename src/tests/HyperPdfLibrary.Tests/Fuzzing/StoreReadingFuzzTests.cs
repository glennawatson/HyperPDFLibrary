// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks reference resolution at its chain limit and decoding of cached values.</summary>
public sealed class StoreReadingFuzzTests
{
    /// <summary>A bad entry gets one repair attempt, only when recovery is enabled, and the recovered object is returned to the original caller.</summary>
    [Test]
    public void FailedLoadRetriesWithRebuiltOffsets() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (value, recovery, attempted, withContext) =>
        {
            var bytes = Encoding.ASCII.GetBytes($"%PDF-1.7\n1 0 obj {value} endobj\n");
            using var store = new PdfObjectStore(new MemoryPdfByteSource(bytes), true, new())
            {
                Context = withContext ? PdfOpenContext.Create(new() { Recovery = recovery }) : null,
                RepairTriedState = attempted,
            };
            store.XrefState.Trailer = new(store);
            store.XrefState.Set(1, XrefEntryType.InFile, bytes.Length, 0);
            var found = StoreReading.GetObject(store, new(1, 0));
            var repaired = !attempted && (!withContext || recovery);
            return store.RepairTriedState == (attempted || repaired) && (repaired ? found == PdfValue.FromInteger(value) : found.IsNull)
                && StoreRepairs.GetDiagnostics(store).Any(static item => item.Code == PdfDiagnosticCode.BrokenObject) == (repaired && withContext);
        });

    /// <summary>A chain that reaches a value on the last step is valid. One more reference is cut off and reported.</summary>
    [Test]
    public void ReferenceLimitCountsDereferences() =>
        Gen.Select(Gen.Bool, Gen.Int).Sample(static (tooLong, number) =>
        {
            using var store = new PdfObjectStore(new MemoryPdfByteSource([]), true, new()) { Context = PdfOpenContext.Create(new()) };
            store.NextNumberState = 1;
            var value = PdfValue.FromInteger(number);
            var length = PdfLimits.MaxReferenceChain + (tooLong ? 1 : 0);
            for (var i = 0; i < length; i++)
            {
                value = PdfValue.FromReference(StoreEditing.Add(store, value));
            }

            var resolved = StoreReading.Resolve(store, value);
            var diagnostics = StoreRepairs.GetDiagnostics(store);
            return tooLong
                ? resolved.IsNull && diagnostics.Single().Code == PdfDiagnosticCode.RecursionLimit
                : resolved == PdfValue.FromInteger(number) && diagnostics.Length == 0;
        });

    /// <summary>Stored nulls and unrecognised cache entries both resolve as missing values; scalars retain their payload.</summary>
    [Test]
    public void CacheRoundTripsScalars() =>
        Gen.Int.Sample(static number =>
        {
            var value = PdfValue.FromInteger(number);
            return StoreReading.Unbox(StoreReading.Box(value)) == value && StoreReading.Unbox(StoreReading.Box(default)).IsNull
                && StoreReading.Unbox(new()).IsNull;
        });
}
