// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ownership and rollback of failed save-time replacements.</summary>
public sealed class PdfGuardTransactionsFuzzTests
{
    /// <summary>A failed guard releases only the transaction it opened and never undoes another editor's work.</summary>
    [Test]
    public void FailedReplacementLeavesTheCallerInControl() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).Sample(static (payload, joined, beyondLimit) =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            using var outer = joined ? StoreTransactions.BeginTransaction(store, "Outer edit") : null;
            var id = StoreEditing.Add(store, PdfValue.FromString(payload));
            try
            {
                PdfGuardTransactions.Replace(store, "Guard", new(beyondLimit ? PdfLimits.MaxObjectNumber + 1 : 0, 0), PdfValue.Null);
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return ReferenceEquals(outer, StoreTransactions.GetCurrentTransaction(store))
                    && StoreReading.GetObject(store, id).AsStringBytes().SequenceEqual(payload)
                    && StoreTransactions.GetHistory(store).UndoCount == 0;
            }
        });
}
